using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Azure
{
    [Collection(AzuriteCollection.Name)]
    public class AzureStreamTests
    {
        readonly AzuriteFixture azurite;

        public AzureStreamTests(AzuriteFixture azurite) => this.azurite = azurite;

        static byte[] PdfBytes(int length)
        {
            var bytes = new byte[length];
            new Random(7).NextBytes(bytes);
            var header = Encoding.ASCII.GetBytes("%PDF-1.4");
            Array.Copy(header, bytes, header.Length);
            return bytes;
        }

        [Fact]
        public async Task Multi_block_stream_upload_stores_identical_bytes()
        {
            var repository = await azurite.CreateRepositoryAsync();
            var bytes = PdfBytes(9_000_000);

            using (var stream = repository.GetStream("big.pdf", new List<FileMeta> { new FileMeta("SourceName", "big.pdf") }))
            {
                for (var offset = 0; offset < bytes.Length; offset += 65_536)
                    stream.Write(bytes, offset, Math.Min(65_536, bytes.Length - offset));
            }

            Assert.Equal(bytes, (await repository.DownloadAsync("big.pdf", cancellationToken: Ct)).Data);
            var properties = (await azurite.GetContainer(repository).GetBlobClient("original/big.pdf").GetPropertiesAsync(cancellationToken: Ct)).Value;
            Assert.Equal("application/pdf", properties.ContentType);
            Assert.Equal("big.pdf", properties.Metadata["SourceName"]);
        }

        [Fact]
        public async Task Disposed_without_writes_stores_empty_blob()
        {
            var repository = await azurite.CreateRepositoryAsync();

            repository.GetStream("empty.bin", new List<FileMeta>()).Dispose();

            var file = await repository.DownloadAsync("empty.bin", cancellationToken: Ct);
            Assert.NotNull(file);
            Assert.Empty(file.Data);
        }

        [Fact]
        public void Stream_failure_surfaces_from_write_or_dispose()
        {
            var repository = azurite.CreateUnreachableRepository(o => o.MaxRetries = 0);
            var bytes = PdfBytes(5_000_000);

            var error = Record.Exception(() =>
            {
                using (var stream = repository.GetStream("a.pdf", new List<FileMeta>()))
                    stream.Write(bytes, 0, bytes.Length);
            });

            AzuriteFixture.AssertStorageFailure(error);
        }

        [Fact]
        public async Task Ginormous_provider_uploads_through_stream()
        {
            var repository = await azurite.CreateRepositoryAsync();
            var provider = new GinormousFilesMultipartStreamProvider(repository, new FileGenerator());
            var posted = PdfBytes(1000);
            var content = new MultipartFormDataContent();
            content.Add(new ByteArrayContent(posted), "file", "song.mp3");

            await content.ReadAsMultipartAsync(provider);

            var entry = Assert.Single(provider.FileData);
            Assert.Equal(posted, (await repository.DownloadAsync(entry.FileName, cancellationToken: Ct)).Data);
        }
    }
}
