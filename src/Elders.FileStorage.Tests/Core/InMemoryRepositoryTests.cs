using System.Collections.Generic;
using System.Threading.Tasks;
using FileStorage.FileFormats;
using FileStorage.InMemoryFileStorage;
using FileStorage.Tests.Helpers;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Core
{
    public class InMemoryRepositoryTests
    {
        static InMemoryFileStorageRepository CreateRepository(IFileGenerator generator = null)
        {
            var settings = new InMemoryFileStorageSettings().UseFileGenerator(generator ?? new FileGenerator());
            return new InMemoryFileStorageRepository(settings);
        }

        [Fact]
        public async Task Upload_then_download_returns_same_bytes()
        {
            var repository = CreateRepository();

            await repository.UploadAsync("a.bin", new byte[] { 1, 2, 3 }, new List<FileMeta>(), cancellationToken: Ct);
            var file = await repository.DownloadAsync("a.bin", cancellationToken: Ct);

            Assert.Equal(new byte[] { 1, 2, 3 }, file.Data);
        }

        [Fact]
        public async Task Download_missing_returns_null()
        {
            var repository = CreateRepository();

            Assert.Null(await repository.DownloadAsync("missing.bin", cancellationToken: Ct));
        }

        [Fact]
        public async Task Download_missing_generated_format_returns_null()
        {
            var repository = CreateRepository(new FileGenerator(new IFileFormat[] { new Original() }));

            Assert.Null(await repository.DownloadAsync("missing.bin", "thumb", cancellationToken: Ct));
        }

        [Fact]
        public async Task Delete_missing_does_not_throw()
        {
            var repository = CreateRepository();

            await repository.DeleteAsync("missing.bin", cancellationToken: Ct);
        }

        [Fact]
        public async Task Delete_removes_every_registered_format()
        {
            var repository = CreateRepository(new FileGenerator(new IFileFormat[] { new CopyFormat() }));
            await repository.UploadAsync("a.bin", new byte[] { 1 }, new List<FileMeta>(), Original.FormatName, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 1 }, new List<FileMeta>(), "copy", cancellationToken: Ct);

            await repository.DeleteAsync("a.bin", cancellationToken: Ct);

            Assert.Null(await repository.DownloadAsync("a.bin", Original.FormatName, cancellationToken: Ct));
            Assert.Null(await repository.DownloadAsync("a.bin", "copy", cancellationToken: Ct));
        }
    }
}
