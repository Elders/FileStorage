using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.AmazonS3
{
    [Collection(S3Collection.Name)]
    public class S3StreamTests
    {
        readonly S3Fixture s3;

        public S3StreamTests(S3Fixture s3) => this.s3 = s3;

        static byte[] PdfBytes(int length)
        {
            var bytes = new byte[length];
            new Random(7).NextBytes(bytes);
            var header = Encoding.ASCII.GetBytes("%PDF-1.4");
            Array.Copy(header, bytes, header.Length);
            return bytes;
        }

        [Fact]
        public async Task Multi_part_stream_upload_stores_identical_bytes_with_headers_and_metadata()
        {
            var repository = await s3.CreateRepositoryAsync();
            var bytes = PdfBytes(18_000_000);

            using (var stream = repository.GetStream("big.pdf", new List<FileMeta> { new FileMeta("SourceName", "big.pdf") }))
            {
                for (var offset = 0; offset < bytes.Length; offset += 65_536)
                    stream.Write(bytes, offset, Math.Min(65_536, bytes.Length - offset));
            }

            Assert.Equal(bytes, (await repository.DownloadAsync("big.pdf", cancellationToken: Ct)).Data);
            var head = await repository.Client.GetObjectMetadataAsync(repository.BucketName, "original/big.pdf", Ct);
            Assert.Equal("application/pdf", head.Headers.ContentType);
            Assert.Equal("public, max-age=259200", head.Headers.CacheControl);
            Assert.Equal("big.pdf", head.Metadata["sourcename"]);
        }

        [Fact]
        public async Task Small_stream_upload_is_stored()
        {
            var repository = await s3.CreateRepositoryAsync();
            var bytes = PdfBytes(1000);

            using (var stream = repository.GetStream("small.pdf", new List<FileMeta>()))
                await stream.WriteAsync(bytes, 0, bytes.Length, Ct);

            Assert.Equal(bytes, (await repository.DownloadAsync("small.pdf", cancellationToken: Ct)).Data);
            Assert.Equal("application/pdf", (await repository.Client.GetObjectMetadataAsync(repository.BucketName, "original/small.pdf", Ct)).Headers.ContentType);
        }

        [Fact]
        public async Task Disposed_without_writes_stores_empty_object()
        {
            var repository = await s3.CreateRepositoryAsync();

            repository.GetStream("empty.bin", new List<FileMeta>()).Dispose();

            Assert.Empty((await repository.DownloadAsync("empty.bin", cancellationToken: Ct)).Data);
        }

        [Fact]
        public async Task Object_is_not_visible_before_dispose()
        {
            var repository = await s3.CreateRepositoryAsync();
            var bytes = PdfBytes(9_000_000);

            using (var stream = repository.GetStream("big.pdf", new List<FileMeta>()))
            {
                stream.Write(bytes, 0, bytes.Length);
                Assert.False(await repository.FileExistsAsync("big.pdf", cancellationToken: Ct));
            }

            Assert.True(await repository.FileExistsAsync("big.pdf", cancellationToken: Ct));
        }

        [Fact]
        public void Stream_failure_surfaces_from_write_or_dispose()
        {
            var repository = s3.CreateUnreachableRepository();
            var bytes = PdfBytes(9_000_000);

            var error = Record.Exception(() =>
            {
                using (var stream = repository.GetStream("a.pdf", new List<FileMeta>()))
                    stream.Write(bytes, 0, bytes.Length);
            });

            Assert.NotNull(error);
        }
    }
}
