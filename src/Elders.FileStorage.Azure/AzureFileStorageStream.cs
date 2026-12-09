using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;

namespace FileStorage.Azure
{
    /// <summary>Write-only stream that uploads in blocks and commits the blob on dispose.</summary>
    public class AzureFileStorageStream : Stream
    {
        const int BlockSize = 4_000_000;
        const int MimeSampleSize = 100;

        readonly BlockBlobClient blob;
        readonly IDictionary<string, string> metadata;
        readonly Func<byte[], BlobHttpHeaders> createHeaders;
        readonly TimeSpan? operationTimeout;
        readonly List<string> blockIds = new List<string>();

        MemoryStream buffer = new MemoryStream();
        BlobHttpHeaders headers;
        long staged;
        bool failed;
        bool disposed;

        internal AzureFileStorageStream(BlockBlobClient blob, IDictionary<string, string> metadata, Func<byte[], BlobHttpHeaders> createHeaders, TimeSpan? operationTimeout)
        {
            this.blob = blob;
            this.metadata = metadata;
            this.createHeaders = createHeaders;
            this.operationTimeout = operationTimeout;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => disposed == false;

        public override long Length => staged + buffer.Length;

        public override long Position
        {
            get => Length;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                var chunk = (int)Math.Min(count, BlockSize - this.buffer.Length);
                this.buffer.Write(buffer, offset, chunk);
                offset += chunk;
                count -= chunk;

                if (this.buffer.Length >= BlockSize)
                    StageBuffer();
            }
        }

        public override void Flush()
        {
            StageBuffer();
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
                {
                    StageBuffer();
                    var commitOptions = new CommitBlockListOptions { HttpHeaders = headers ?? createHeaders(new byte[0]), Metadata = metadata };
                    Run(token => blob.CommitBlockList(blockIds, commitOptions, token));
                }
            }
            finally
            {
                buffer.Dispose();
                base.Dispose(disposing);
            }
        }

        void StageBuffer()
        {
            if (buffer.Length == 0)
                return;

            if (headers is null)
            {
                var sample = new byte[Math.Min(MimeSampleSize, buffer.Length)];
                Array.Copy(buffer.GetBuffer(), sample, sample.Length);
                headers = createHeaders(sample);
            }

            var blockId = Convert.ToBase64String(BitConverter.GetBytes(staged));
            buffer.Position = 0;
            try
            {
                Run(token => blob.StageBlock(blockId, buffer, cancellationToken: token));
            }
            catch
            {
                failed = true;
                throw;
            }

            blockIds.Add(blockId);
            staged += buffer.Length;
            buffer = new MemoryStream();
        }

        void Run(Action<CancellationToken> operation)
        {
            if (operationTimeout.HasValue == false)
            {
                operation(CancellationToken.None);
                return;
            }

            using (var timeout = new CancellationTokenSource(operationTimeout.Value))
            {
                try
                {
                    operation(timeout.Token);
                }
                catch (OperationCanceledException ex) when (timeout.IsCancellationRequested)
                {
                    throw new TimeoutException($"The storage call did not complete within {operationTimeout.Value}.", ex);
                }
            }
        }
    }
}
