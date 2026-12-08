using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using FileStorage.InMemoryFileStorage;
using FileStorage.Tests.Helpers;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Core
{
    public class MultipartProviderTests
    {
        static readonly byte[] Posted = { 9, 8, 7, 6 };

        static MultipartFormDataContent CreateContent()
        {
            var content = new MultipartFormDataContent();
            content.Add(new ByteArrayContent(Posted), "file", "song.mp3");
            return content;
        }

        [Fact]
        public async Task Custom_provider_uploads_original()
        {
            var generator = new FileGenerator();
            var repository = new InMemoryFileStorageRepository(new InMemoryFileStorageSettings().UseFileGenerator(generator));
            var provider = new CustomMultipartStreamProvider(repository, generator);

            await CreateContent().ReadAsMultipartAsync(provider);

            var entry = Assert.Single(provider.FileData);
            var stored = await repository.DownloadAsync(entry.FileName, cancellationToken: Ct);
            Assert.Equal(Posted, stored.Data);
        }

        [Fact]
        public async Task Custom_provider_surfaces_upload_failure()
        {
            var provider = new CustomMultipartStreamProvider(new FailingUploadRepository(), new FileGenerator());

            var error = await Assert.ThrowsAsync<IOException>(() => CreateContent().ReadAsMultipartAsync(provider));

            Assert.Equal("boom", error.Message);
        }
    }
}
