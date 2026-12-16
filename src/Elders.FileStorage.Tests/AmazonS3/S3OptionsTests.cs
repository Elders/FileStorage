using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FileStorage.AmazonS3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.AmazonS3
{
    public class S3OptionsTests
    {
        static AmazonS3StorageOptions Valid(Action<AmazonS3StorageOptions> configure = null)
        {
            var options = new AmazonS3StorageOptions { BucketName = "my-bucket", Region = "eu-west-1" };
            configure?.Invoke(options);
            return options;
        }

        [Fact]
        public void Valid_options_pass()
        {
            Valid().Validate();
        }

        [Theory]
        [InlineData("Upper")]
        [InlineData("ab")]
        [InlineData("-bucket")]
        [InlineData("a..b")]
        public void Invalid_bucket_names_are_rejected(string name)
        {
            Assert.Throws<ArgumentException>(() => Valid(o => o.BucketName = name).Validate());
        }

        [Fact]
        public void Region_or_service_url_is_required()
        {
            Assert.Throws<ArgumentException>(() => Valid(o => o.Region = null).Validate());
            Valid(o => { o.Region = null; o.ServiceUrl = "http://localhost:9000"; }).Validate();
        }

        [Fact]
        public void Keys_must_be_set_together()
        {
            Assert.Throws<ArgumentException>(() => Valid(o => o.AccessKey = "a").Validate());
        }

        [Fact]
        public void Cdn_links_with_expiry_require_cloudfront_keys()
        {
            Assert.Throws<ArgumentException>(() => Valid(o => { o.CdnUrl = "https://cdn.example.com"; o.UrlTtlInSeconds = 60; }).Validate());
            Assert.Throws<ArgumentException>(() => Valid(o => { o.CloudFrontKeyPairId = "K1"; o.CloudFrontPrivateKey = "pem"; }).Validate());
        }

#if NET
        [Fact]
        public async Task Cloudfront_links_are_signed()
        {
            using (var rsa = System.Security.Cryptography.RSA.Create(2048))
            {
                var repository = new AmazonS3FileStorageRepository(Valid(o =>
                {
                    o.CdnUrl = "https://cdn.example.com";
                    o.UrlTtlInSeconds = 600;
                    o.CloudFrontKeyPairId = "K2JCJMDEHXQW5F";
                    o.CloudFrontPrivateKey = rsa.ExportRSAPrivateKeyPem();
                }), new FileGenerator());

                var link = await repository.GetFileUriAsync("a b.pdf", cancellationToken: Ct);

                Assert.StartsWith("https://cdn.example.com/original/a%20b.pdf?", link);
                Assert.Contains("Signature=", link);
                Assert.Contains("Key-Pair-Id=K2JCJMDEHXQW5F", link);
                Assert.Contains("Expires=", link);
            }
        }
#endif

        [Fact]
        public void AddAmazonS3Storage_binds_section_and_resolves_same_instance()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
            {
                ["AmazonS3Storage:BucketName"] = "files",
                ["AmazonS3Storage:Region"] = "eu-west-1",
            }).Build());
            services.AddAmazonS3Storage();

            using (var provider = services.BuildServiceProvider())
            {
                var concrete = provider.GetRequiredService<AmazonS3FileStorageRepository>();
                Assert.Same(concrete, provider.GetRequiredService<IFileStorageRepository>());
                Assert.Equal("files", concrete.BucketName);
            }
        }

        [Fact]
        public void AddAmazonS3Storage_with_missing_bucket_fails_validation()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddAmazonS3Storage();

            using (var provider = services.BuildServiceProvider())
                Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IFileStorageRepository>());
        }
    }
}
