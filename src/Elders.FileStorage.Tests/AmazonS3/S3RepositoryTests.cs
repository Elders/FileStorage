using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Amazon.S3;
using Amazon.S3.Model;
using FileStorage.FileFormats;
using FileStorage.Tests.Helpers;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.AmazonS3
{
    [Collection(S3Collection.Name)]
    public class S3RepositoryTests
    {
        static readonly List<FileMeta> NoMeta = new List<FileMeta>();
        readonly S3Fixture s3;

        public S3RepositoryTests(S3Fixture s3) => this.s3 = s3;

        static byte[] PdfBytes(int length)
        {
            var bytes = new byte[length];
            new Random(7).NextBytes(bytes);
            var header = Encoding.ASCII.GetBytes("%PDF-1.4");
            Array.Copy(header, bytes, header.Length);
            return bytes;
        }

        [Theory]
        [InlineData("us-east-1")]
        [InlineData("eu-west-1")]
        [InlineData("eu-central-1")]
        public async Task Ensure_bucket_exists_can_be_called_again(string region)
        {
            var repository = await s3.CreateRepositoryAsync(o => o.Region = region);

            await repository.EnsureBucketExistsAsync(Ct);

            await repository.UploadAsync("a.txt", new byte[] { 1 }, NoMeta, cancellationToken: Ct);
            Assert.True(await repository.FileExistsAsync("a.txt", cancellationToken: Ct));
        }

        [Fact]
        public async Task Upload_then_download_returns_identical_bytes_and_pdf_content_type()
        {
            var repository = await s3.CreateRepositoryAsync();
            var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 test");

            await repository.UploadAsync("competition-files/a.pdf", pdf, NoMeta, cancellationToken: Ct);

            Assert.Equal(pdf, (await repository.DownloadAsync("competition-files/a.pdf", cancellationToken: Ct)).Data);
            var head = await repository.Client.GetObjectMetadataAsync(repository.BucketName, "original/competition-files/a.pdf", Ct);
            Assert.Equal("application/pdf", head.Headers.ContentType);
            Assert.Equal("public, max-age=259200", head.Headers.CacheControl);
        }

        [Fact]
        public async Task Upload_overwrites_existing()
        {
            var repository = await s3.CreateRepositoryAsync();

            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 2 }, NoMeta, cancellationToken: Ct);

            Assert.Equal(new byte[] { 2 }, (await repository.DownloadAsync("a.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Upload_stores_metadata_ascii_and_skips_invalid_keys()
        {
            var repository = await s3.CreateRepositoryAsync();
            var metas = new List<FileMeta>
            {
                new FileMeta("SourceName", "song ä\r\n.mp3"),
                new FileMeta("my-key", "x"),
                new FileMeta("ключ", "a"),
            };

            await repository.UploadAsync("a.mp3", new byte[] { 1 }, metas, cancellationToken: Ct);

            var metadata = (await repository.Client.GetObjectMetadataAsync(repository.BucketName, "original/a.mp3", Ct)).Metadata;
            Assert.Equal(2, metadata.Count);
            Assert.Equal("song ???.mp3", metadata["sourcename"]);
            Assert.Equal("x", metadata["my-key"]);
        }

        [Fact]
        public async Task Upload_and_download_zero_bytes()
        {
            var repository = await s3.CreateRepositoryAsync();

            await repository.UploadAsync("empty.bin", new byte[0], NoMeta, cancellationToken: Ct);

            Assert.Empty((await repository.DownloadAsync("empty.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Names_with_spaces_and_unicode_round_trip()
        {
            var repository = await s3.CreateRepositoryAsync();
            const string name = "competition files/ä ö.pdf";

            await repository.UploadAsync(name, new byte[] { 5 }, NoMeta, cancellationToken: Ct);
            Assert.Equal(new byte[] { 5 }, (await repository.DownloadAsync(name, cancellationToken: Ct)).Data);

            await repository.DeleteAsync(name, cancellationToken: Ct);
            Assert.Null(await repository.DownloadAsync(name, cancellationToken: Ct));
        }

        [Fact]
        public async Task Download_missing_returns_null()
        {
            var repository = await s3.CreateRepositoryAsync();

            Assert.Null(await repository.DownloadAsync("missing.bin", cancellationToken: Ct));
        }

        [Fact]
        public async Task Download_with_missing_bucket_throws()
        {
            var repository = new global::FileStorage.AmazonS3.AmazonS3FileStorageRepository(s3.CreateOptions(), new FileGenerator());

            var error = await Assert.ThrowsAsync<AmazonS3Exception>(() => repository.DownloadAsync("a.bin", cancellationToken: Ct));

            Assert.Equal("NoSuchBucket", error.ErrorCode);
        }

        [Fact]
        public async Task FileExists_reports_presence()
        {
            var repository = await s3.CreateRepositoryAsync();
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);

            Assert.True(await repository.FileExistsAsync("a.bin", cancellationToken: Ct));
            Assert.False(await repository.FileExistsAsync("b.bin", cancellationToken: Ct));
        }

        [Fact]
        public async Task Delete_removes_all_generator_formats()
        {
            var repository = await s3.CreateRepositoryAsync(generator: new FileGenerator(new IFileFormat[] { new CopyFormat() }));
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, Original.FormatName, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, "copy", cancellationToken: Ct);

            await repository.DeleteAsync("a.bin", cancellationToken: Ct);

            var listed = await repository.Client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = repository.BucketName }, Ct);
            Assert.Empty(listed.S3Objects ?? new List<S3Object>());
        }

        [Fact]
        public async Task Delete_missing_does_not_throw()
        {
            var repository = await s3.CreateRepositoryAsync();

            await repository.DeleteAsync("missing.bin", cancellationToken: Ct);
        }

        [Fact]
        public async Task Plain_link_is_the_path_style_object_url()
        {
            var repository = await s3.CreateRepositoryAsync();

            var link = await repository.GetFileUriAsync("competition files/ä.pdf", cancellationToken: Ct);

            Assert.Equal($"{s3.ServiceUrl}/{repository.BucketName}/original/competition%20files/%C3%A4.pdf", link);
        }

        [Fact]
        public async Task Signed_link_downloads_the_file()
        {
            var repository = await s3.CreateRepositoryAsync(o => o.UrlTtlInSeconds = 600);
            await repository.UploadAsync("a b.pdf", new byte[] { 7, 8 }, NoMeta, cancellationToken: Ct);

            var link = await repository.GetFileUriAsync("a b.pdf", cancellationToken: Ct);

            Assert.Contains("X-Amz-Signature=", link);
            using (var http = new HttpClient())
            using (var response = await http.GetAsync(link, Ct))
#if NET
                Assert.Equal(new byte[] { 7, 8 }, await response.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(Ct));
#else
                Assert.Equal(new byte[] { 7, 8 }, await response.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync());
#endif
        }

        [Fact]
        public async Task Cdn_link_without_expiry_uses_cdn_host()
        {
            var repository = await s3.CreateRepositoryAsync(o => o.CdnUrl = "https://cdn.example.com/");

            Assert.Equal("https://cdn.example.com/copy/a%20b.pdf", await repository.GetFileUriAsync("a b.pdf", "copy", cancellationToken: Ct));
        }

        [Fact]
        public async Task Virtual_hosted_link_on_aws()
        {
            var repository = new global::FileStorage.AmazonS3.AmazonS3FileStorageRepository(new global::FileStorage.AmazonS3.AmazonS3StorageOptions { BucketName = "my-bucket", Region = "eu-west-1" }, new FileGenerator());

            Assert.Equal("https://my-bucket.s3.eu-west-1.amazonaws.com/original/a.pdf", await repository.GetFileUriAsync("a.pdf", cancellationToken: Ct));
        }

        [Fact]
        public async Task Unreachable_endpoint_surfaces_failure()
        {
            var repository = s3.CreateUnreachableRepository();

            await Assert.ThrowsAnyAsync<Exception>(() => repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct));
        }

        [Fact]
        public async Task Operation_timeout_throws_timeout_exception()
        {
            var repository = s3.CreateUnreachableRepository(o =>
            {
                o.ServiceUrl = "http://10.255.255.1";
                o.OperationTimeout = TimeSpan.FromMilliseconds(300);
            });

            await Assert.ThrowsAsync<TimeoutException>(() => repository.DownloadAsync("a.bin", cancellationToken: Ct));
        }
    }
}
