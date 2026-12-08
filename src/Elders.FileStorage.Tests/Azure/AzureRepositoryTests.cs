using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Azure;
using FileStorage.FileFormats;
using FileStorage.Tests.Helpers;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Azure
{
    [Collection(AzuriteCollection.Name)]
    public class AzureRepositoryTests
    {
        static readonly List<FileMeta> NoMeta = new List<FileMeta>();
        readonly AzuriteFixture azurite;

        public AzureRepositoryTests(AzuriteFixture azurite) => this.azurite = azurite;

        [Fact]
        public async Task Upload_then_download_returns_identical_bytes_and_pdf_content_type()
        {
            var repository = await azurite.CreateRepositoryAsync();
            var name = $"competition-files/{Guid.NewGuid()}.pdf";
            var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 test");

            await repository.UploadAsync(name, pdf, NoMeta, Original.FormatName, cancellationToken: Ct);
            var file = await repository.DownloadAsync(name, Original.FormatName, cancellationToken: Ct);

            Assert.Equal(pdf, file.Data);
            var properties = (await azurite.GetContainer(repository).GetBlobClient($"original/{name}").GetPropertiesAsync(cancellationToken: Ct)).Value;
            Assert.Equal("application/pdf", properties.ContentType);
            Assert.Equal("public, max-age=259200", properties.CacheControl);
        }

        [Fact]
        public async Task Upload_overwrites_existing()
        {
            var repository = await azurite.CreateRepositoryAsync();

            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 2 }, NoMeta, cancellationToken: Ct);

            Assert.Equal(new byte[] { 2 }, (await repository.DownloadAsync("a.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Upload_stores_metadata_ascii_and_skips_invalid_keys()
        {
            var repository = await azurite.CreateRepositoryAsync();
            var metas = new List<FileMeta>
            {
                new FileMeta("SourceName", "song ä.mp3"),
                new FileMeta("my-key", "x"),
                new FileMeta("ключ", "a"),
                new FileMeta("ключ2", "b"),
            };

            await repository.UploadAsync("a.mp3", new byte[] { 1 }, metas, cancellationToken: Ct);

            var metadata = (await azurite.GetContainer(repository).GetBlobClient("original/a.mp3").GetPropertiesAsync(cancellationToken: Ct)).Value.Metadata;
            Assert.Equal("song ?.mp3", metadata["SourceName"]);
            Assert.Single(metadata);
        }

        [Fact]
        public async Task Upload_metadata_keys_differing_only_in_case_keep_last_value()
        {
            var repository = await azurite.CreateRepositoryAsync();
            var metas = new List<FileMeta> { new FileMeta("SourceName", "first"), new FileMeta("sourcename", "last") };

            await repository.UploadAsync("a.bin", new byte[] { 1 }, metas, cancellationToken: Ct);

            var metadata = (await azurite.GetContainer(repository).GetBlobClient("original/a.bin").GetPropertiesAsync(cancellationToken: Ct)).Value.Metadata;
            Assert.Equal("last", Assert.Single(metadata).Value);
        }

        [Fact]
        public async Task Upload_metadata_value_with_control_characters_is_sanitized()
        {
            var repository = await azurite.CreateRepositoryAsync();
            var metas = new List<FileMeta> { new FileMeta("SourceName", "a\r\nb\tc.mp3") };

            await repository.UploadAsync("a.bin", new byte[] { 1 }, metas, cancellationToken: Ct);

            var metadata = (await azurite.GetContainer(repository).GetBlobClient("original/a.bin").GetPropertiesAsync(cancellationToken: Ct)).Value.Metadata;
            Assert.Equal("a??b?c.mp3", metadata["SourceName"]);
        }

        [Fact]
        public async Task Upload_and_download_zero_bytes()
        {
            var repository = await azurite.CreateRepositoryAsync();

            await repository.UploadAsync("empty.bin", new byte[0], NoMeta, cancellationToken: Ct);
            var file = await repository.DownloadAsync("empty.bin", cancellationToken: Ct);

            Assert.NotNull(file);
            Assert.Empty(file.Data);
        }

        [Fact]
        public async Task Names_with_spaces_and_unicode_round_trip()
        {
            var repository = await azurite.CreateRepositoryAsync();
            const string name = "competition files/ä ö.pdf";

            await repository.UploadAsync(name, new byte[] { 5 }, NoMeta, cancellationToken: Ct);
            Assert.Equal(new byte[] { 5 }, (await repository.DownloadAsync(name, cancellationToken: Ct)).Data);

            await repository.DeleteAsync(name, cancellationToken: Ct);
            Assert.Null(await repository.DownloadAsync(name, cancellationToken: Ct));
        }

        [Fact]
        public async Task Download_missing_returns_null()
        {
            var repository = await azurite.CreateRepositoryAsync();

            Assert.Null(await repository.DownloadAsync("missing.bin", cancellationToken: Ct));
        }

        [Fact]
        public async Task Download_with_missing_container_throws()
        {
            var repository = new global::FileStorage.Azure.AzureFileStorageRepository(azurite.CreateOptions(), new FileGenerator());

            var error = await Assert.ThrowsAsync<RequestFailedException>(() => repository.DownloadAsync("a.bin", cancellationToken: Ct));

            Assert.Equal("ContainerNotFound", error.ErrorCode);
        }

        [Fact]
        public async Task Download_ignores_cdn_url()
        {
            var repository = await azurite.CreateRepositoryAsync(o => o.CdnUrl = "http://127.0.0.1:1");

            await repository.UploadAsync("a.bin", new byte[] { 3 }, NoMeta, cancellationToken: Ct);

            Assert.Equal(new byte[] { 3 }, (await repository.DownloadAsync("a.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Delete_removes_all_generator_formats()
        {
            var repository = await azurite.CreateRepositoryAsync(generator: new FileGenerator(new IFileFormat[] { new CopyFormat() }));
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, Original.FormatName, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, "copy", cancellationToken: Ct);

            await repository.DeleteAsync("a.bin", cancellationToken: Ct);

            Assert.Null(await repository.DownloadAsync("a.bin", Original.FormatName, cancellationToken: Ct));
            Assert.Null(await repository.DownloadAsync("a.bin", "copy", cancellationToken: Ct));
            await foreach (var blob in azurite.GetContainer(repository).GetBlobsAsync(cancellationToken: Ct))
                Assert.Fail($"unexpected blob {blob.Name}");
        }

        [Fact]
        public async Task Delete_missing_does_not_throw()
        {
            var repository = await azurite.CreateRepositoryAsync();

            await repository.DeleteAsync("missing.bin", cancellationToken: Ct);
        }

        [Fact]
        public async Task FileExists_reports_presence()
        {
            var repository = await azurite.CreateRepositoryAsync();
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);

            Assert.True(await repository.FileExistsAsync("a.bin", cancellationToken: Ct));
            Assert.False(await repository.FileExistsAsync("b.bin", cancellationToken: Ct));
        }
    }
}
