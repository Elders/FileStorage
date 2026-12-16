using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Amazon.S3.Model;

namespace FileStorage.AmazonS3
{
    /// <summary>
    /// Write-only stream that uploads in parts and completes the object on dispose.
    /// Objects smaller than one part are stored with a single request on dispose.
    /// </summary>
    public class AmazonS3FileStorageStream : Stream
    {
        internal const int PartSize = 8 * 1024 * 1024;
        const int MimeSampleSize = 100;

        readonly AmazonS3FileStorageRepository repository;
        readonly string key;
        readonly IDictionary<string, string> metadata;
        readonly List<PartETag> parts = new List<PartETag>();

        MemoryStream buffer = new MemoryStream();
        string contentType;
        string uploadId;
        long uploaded;
        bool failed;
        bool disposed;

        internal AmazonS3FileStorageStream(AmazonS3FileStorageRepository repository, string key, IDictionary<string, string> metadata)
        {
            this.repository = repository;
            this.key = key;
            this.metadata = metadata;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => disposed == false;

        public override long Length => uploaded + buffer.Length;

        public override long Position
        {
            get => Length;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (failed)
                throw new InvalidOperationException("A previous part failed to upload.");

            while (count > 0)
            {
                var chunk = (int)Math.Min(count, PartSize - this.buffer.Length);
                this.buffer.Write(buffer, offset, chunk);
                offset += chunk;
                count -= chunk;

                if (this.buffer.Length >= PartSize)
                    Run(UploadPartAsync);
            }
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposed)
                return;
            disposed = true;

            try
            {
                if (disposing && failed == false)
                    Run(CompleteAsync);
            }
            finally
            {
                buffer.Dispose();
                base.Dispose(disposing);
            }
        }

        async Task UploadPartAsync(CancellationToken token)
        {
            if (uploadId is null)
            {
                var request = new InitiateMultipartUploadRequest { BucketName = repository.BucketName, Key = key, ContentType = DetectContentType() };
                request.Headers.CacheControl = repository.CacheControl;
                foreach (var meta in metadata)
                    request.Metadata.Add(meta.Key, meta.Value);

                uploadId = (await repository.Client.InitiateMultipartUploadAsync(request, token).ConfigureAwait(false)).UploadId;
            }

            buffer.Position = 0;
            var partNumber = parts.Count + 1;
            var response = await repository.Client.UploadPartAsync(new UploadPartRequest
            {
                BucketName = repository.BucketName,
                Key = key,
                UploadId = uploadId,
                PartNumber = partNumber,
                InputStream = buffer,
                PartSize = buffer.Length,
            }, token).ConfigureAwait(false);

            parts.Add(new PartETag(partNumber, response.ETag));
            uploaded += buffer.Length;
            buffer = new MemoryStream();
        }

        async Task CompleteAsync(CancellationToken token)
        {
            if (uploadId is null)
            {
                var request = new PutObjectRequest { BucketName = repository.BucketName, Key = key, InputStream = buffer, ContentType = DetectContentType() };
                request.Headers.CacheControl = repository.CacheControl;
                foreach (var meta in metadata)
                    request.Metadata.Add(meta.Key, meta.Value);

                buffer.Position = 0;
                await repository.Client.PutObjectAsync(request, token).ConfigureAwait(false);
                return;
            }

            if (buffer.Length > 0)
                await UploadPartAsync(token).ConfigureAwait(false);

            await repository.Client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
            {
                BucketName = repository.BucketName,
                Key = key,
                UploadId = uploadId,
                PartETags = parts,
            }, token).ConfigureAwait(false);
        }

        string DetectContentType()
        {
            if (contentType is null)
            {
                var sample = new byte[Math.Min(MimeSampleSize, buffer.Length)];
                Array.Copy(buffer.GetBuffer(), sample, sample.Length);
                contentType = sample.GetMimeType();
            }
            return contentType;
        }

        void Run(Func<CancellationToken, Task> operation)
        {
            try
            {
                // The SDK only offers async calls; Task.Run keeps a caller's synchronization context out of them.
                Task.Run(() => repository.RunAsync(async token => { await operation(token).ConfigureAwait(false); return true; }, CancellationToken.None)).GetAwaiter().GetResult();
            }
            catch
            {
                failed = true;
                Abort();
                throw;
            }
        }

        void Abort()
        {
            if (uploadId is null)
                return;

            try
            {
                Task.Run(() => repository.Client.AbortMultipartUploadAsync(repository.BucketName, key, uploadId)).GetAwaiter().GetResult();
            }
            catch (Exception)
            {
            }
        }
    }
}
