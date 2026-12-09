using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FileStorage.FileFormats;
using FileStorage.FileSystem;
using FileStorage.Tests.Helpers;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.FileSystem
{
    public sealed class FileSystemRepositoryTests : IDisposable
    {
        static readonly List<FileMeta> NoMeta = new List<FileMeta>();
        readonly string root = Path.Combine(Path.GetTempPath(), "filestorage-tests", Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }

        FileSystemFileStorageRepository Create(Action<FileSystemStorageOptions> configure = null, IFileGenerator generator = null)
        {
            var options = new FileSystemStorageOptions { RootPath = root };
            configure?.Invoke(options);
            return new FileSystemFileStorageRepository(options, generator ?? new FileGenerator());
        }

        string[] FilesOnDisk() => Directory.Exists(root) ? Directory.GetFiles(root, "*", SearchOption.AllDirectories) : new string[0];

        [Fact]
        public async Task Upload_then_download_returns_identical_bytes()
        {
            var repository = Create();
            var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 test");

            await repository.UploadAsync("competition-files/a.pdf", pdf, NoMeta, cancellationToken: Ct);

            Assert.Equal(pdf, (await repository.DownloadAsync("competition-files/a.pdf", cancellationToken: Ct)).Data);
            Assert.Equal(pdf, File.ReadAllBytes(Path.Combine(root, "original", "competition-files", "a.pdf")));
        }

        [Fact]
        public async Task Upload_overwrites_existing_and_leaves_no_temp_files()
        {
            var repository = Create();

            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 2 }, NoMeta, cancellationToken: Ct);

            Assert.Equal(new byte[] { 2 }, (await repository.DownloadAsync("a.bin", cancellationToken: Ct)).Data);
            Assert.Single(FilesOnDisk());
        }

        [Fact]
        public async Task Upload_and_download_zero_bytes()
        {
            var repository = Create();

            await repository.UploadAsync("empty.bin", new byte[0], NoMeta, cancellationToken: Ct);

            Assert.Empty((await repository.DownloadAsync("empty.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Names_with_spaces_and_unicode_round_trip()
        {
            var repository = Create();
            const string name = "competition files/ä ö.pdf";

            await repository.UploadAsync(name, new byte[] { 5 }, NoMeta, cancellationToken: Ct);
            Assert.Equal(new byte[] { 5 }, (await repository.DownloadAsync(name, cancellationToken: Ct)).Data);

            await repository.DeleteAsync(name, cancellationToken: Ct);
            Assert.Null(await repository.DownloadAsync(name, cancellationToken: Ct));
        }

        [Fact]
        public async Task Download_missing_returns_null()
        {
            var repository = Create();

            Assert.Null(await repository.DownloadAsync("missing.bin", cancellationToken: Ct));
            Assert.Null(await repository.DownloadAsync("missing-folder/missing.bin", "copy", cancellationToken: Ct));
        }

        [Fact]
        public async Task FileExists_reports_presence()
        {
            var repository = Create();
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);

            Assert.True(await repository.FileExistsAsync("a.bin", cancellationToken: Ct));
            Assert.False(await repository.FileExistsAsync("b.bin", cancellationToken: Ct));
        }

        [Fact]
        public async Task Delete_removes_all_generator_formats()
        {
            var repository = Create(generator: new FileGenerator(new IFileFormat[] { new CopyFormat() }));
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, Original.FormatName, cancellationToken: Ct);
            await repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, "copy", cancellationToken: Ct);

            await repository.DeleteAsync("a.bin", cancellationToken: Ct);

            Assert.Empty(FilesOnDisk());
        }

        [Fact]
        public async Task Delete_missing_does_not_throw()
        {
            await Create().DeleteAsync("missing/missing.bin", cancellationToken: Ct);
        }

        [Theory]
        [InlineData("../outside.bin")]
        [InlineData("a/../../outside.bin")]
        [InlineData("a//b.bin")]
        [InlineData("..")]
        public async Task Names_that_leave_the_format_folder_are_rejected(string name)
        {
            var repository = Create();

            await Assert.ThrowsAsync<ArgumentException>(() => repository.UploadAsync(name, new byte[] { 1 }, NoMeta, cancellationToken: Ct));
            Assert.Empty(FilesOnDisk());
        }

        [Theory]
        [InlineData("..")]
        [InlineData("a/b")]
        public async Task Invalid_formats_are_rejected(string format)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => Create().UploadAsync("a.bin", new byte[] { 1 }, NoMeta, format, cancellationToken: Ct));
        }

        [Fact]
        public async Task Link_without_base_url_is_the_file_path()
        {
            var repository = Create();
            await repository.UploadAsync("a b.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct);

            var link = await repository.GetFileUriAsync("a b.bin", cancellationToken: Ct);

            Assert.Equal(Path.Combine(Path.GetFullPath(root), "original", "a b.bin"), link);
            Assert.True(File.Exists(link));
        }

        [Fact]
        public async Task Link_with_base_url_escapes_each_segment()
        {
            var repository = Create(o => o.BaseUrl = "https://files.example.com/media/");

            var link = await repository.GetFileUriAsync("competition files/ä.pdf", "copy", cancellationToken: Ct);

            Assert.Equal("https://files.example.com/media/copy/competition%20files/%C3%A4.pdf", link);
        }

        [Fact]
        public async Task Stream_upload_is_visible_only_after_dispose()
        {
            var repository = Create();
            var bytes = new byte[3_000_000];
            new Random(3).NextBytes(bytes);

            using (var stream = repository.GetStream("big.bin", NoMeta))
            {
                for (var offset = 0; offset < bytes.Length; offset += 65_536)
                    await stream.WriteAsync(bytes, offset, Math.Min(65_536, bytes.Length - offset), Ct);

                Assert.False(await repository.FileExistsAsync("big.bin", cancellationToken: Ct));
            }

            Assert.Equal(bytes, (await repository.DownloadAsync("big.bin", cancellationToken: Ct)).Data);
            Assert.Single(FilesOnDisk());
        }

        [Fact]
        public async Task Stream_disposed_without_writes_stores_empty_file()
        {
            var repository = Create();

            repository.GetStream("empty.bin", NoMeta).Dispose();

            Assert.Empty((await repository.DownloadAsync("empty.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Cancelled_token_is_honoured()
        {
            var repository = Create();
            var cancelled = new CancellationToken(canceled: true);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: cancelled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.FileExistsAsync("a.bin", cancellationToken: cancelled));
            Assert.Empty(FilesOnDisk());
        }

        [Fact]
        public void Constructor_validates_options()
        {
            Assert.Throws<ArgumentException>(() => new FileSystemFileStorageRepository(new FileSystemStorageOptions(), new FileGenerator()));
            Assert.Throws<ArgumentException>(() => new FileSystemFileStorageRepository(new FileSystemStorageOptions { RootPath = root, BaseUrl = "ftp://x" }, new FileGenerator()));
        }
    }
}
