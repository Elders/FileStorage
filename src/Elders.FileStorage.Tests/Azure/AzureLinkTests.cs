using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Azure.Storage.Blobs;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Azure
{
    [Collection(AzuriteCollection.Name)]
    public class AzureLinkTests
    {
        static readonly List<FileMeta> NoMeta = new List<FileMeta>();
        static readonly byte[] Bytes = { 1, 2, 3 };
        readonly AzuriteFixture azurite;

        public AzureLinkTests(AzuriteFixture azurite) => this.azurite = azurite;

        [Fact]
        public async Task No_cdn_no_ttl_returns_plain_blob_uri()
        {
            var repository = await azurite.CreateRepositoryAsync();

            var link = await repository.GetFileUriAsync("a.pdf", cancellationToken: Ct);

            Assert.Equal(azurite.GetContainer(repository).GetBlobClient("original/a.pdf").Uri.AbsoluteUri, link);
        }

        [Fact]
        public async Task Link_for_name_with_spaces_and_unicode_is_escaped()
        {
            var repository = await azurite.CreateRepositoryAsync();

            var link = await repository.GetFileUriAsync("competition files/ä ö.pdf", cancellationToken: Ct);

            Assert.EndsWith("/original/competition%20files/%C3%A4%20%C3%B6.pdf", link);
        }

        [Fact]
        public async Task No_cdn_with_ttl_returns_sas_that_downloads()
        {
            var repository = await azurite.CreateRepositoryAsync(o => o.UrlTtlInSeconds = 3600);
            await repository.UploadAsync("a.pdf", Bytes, NoMeta, cancellationToken: Ct);

            var link = await repository.GetFileUriAsync("a.pdf", cancellationToken: Ct);

            Assert.Contains("sp=r", link);
            Assert.Equal(Bytes, (await new BlobClient(new Uri(link)).DownloadContentAsync(cancellationToken: Ct)).Value.Content.ToArray());
        }

        [Fact]
        public async Task Max_ttl_does_not_overflow()
        {
            var repository = await azurite.CreateRepositoryAsync(o => o.UrlTtlInSeconds = uint.MaxValue);

            var link = await repository.GetFileUriAsync("a.pdf", cancellationToken: Ct);

            var expiry = Regex.Match(link, "se=(\\d{4})").Groups[1].Value;
            Assert.True(int.Parse(expiry) >= 2150, link);
        }

        [Fact]
        public async Task Cdn_url_replaces_host_and_keeps_path_and_sas()
        {
            var repository = await azurite.CreateRepositoryAsync(o => { o.CdnUrl = "https://cdn.example.net"; o.UrlTtlInSeconds = 3600; });

            var link = await repository.GetFileUriAsync("a.pdf", cancellationToken: Ct);

            Assert.StartsWith($"https://cdn.example.net/devstoreaccount1/{repository.Container.Name}/original/a.pdf?", link);
            Assert.Contains("sp=r", link);
        }

        [Fact]
        public async Task Cdn_url_trailing_slash_does_not_double()
        {
            var repository = await azurite.CreateRepositoryAsync(o => o.CdnUrl = "https://cdn.example.net/");

            var link = await repository.GetFileUriAsync("a.pdf", cancellationToken: Ct);

            Assert.StartsWith("https://cdn.example.net/devstoreaccount1/", link);
        }

        [Fact]
        public async Task Link_for_name_with_spaces_and_unicode_downloads()
        {
            var repository = await azurite.CreateRepositoryAsync(o => o.UrlTtlInSeconds = 3600);
            const string name = "competition files/ä ö.pdf";
            await repository.UploadAsync(name, Bytes, NoMeta, cancellationToken: Ct);

            var link = await repository.GetFileUriAsync(name, cancellationToken: Ct);

            Assert.Equal(Bytes, (await new BlobClient(new Uri(link)).DownloadContentAsync(cancellationToken: Ct)).Value.Content.ToArray());
        }
    }
}
