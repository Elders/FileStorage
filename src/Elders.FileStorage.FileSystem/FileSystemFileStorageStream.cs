using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FileStorage.FileSystem
{
    /// <summary>Write-only stream that writes to a temporary file and moves it into place on dispose.</summary>
    public class FileSystemFileStorageStream : Stream
    {
        readonly FileStream file;
        readonly string tempPath;
        readonly string path;

        bool failed;
        bool disposed;

        internal FileSystemFileStorageStream(FileStream file, string tempPath, string path)
        {
            this.file = file;
            this.tempPath = tempPath;
            this.path = path;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => disposed == false;

        public override long Length => file.Length;

        public override long Position
        {
            get => file.Position;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            try
            {
                file.Write(buffer, offset, count);
            }
            catch
            {
                failed = true;
                throw;
            }
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            try
            {
                await file.WriteAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                failed = true;
                throw;
            }
        }

        public override void Flush() => file.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => file.FlushAsync(cancellationToken);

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
                if (disposing)
                {
                    file.Dispose();

                    if (failed)
                        FileSystemFileStorageRepository.TryDelete(tempPath);
                    else
                        FileSystemFileStorageRepository.MoveIntoPlace(tempPath, path);
                }
            }
            catch
            {
                FileSystemFileStorageRepository.TryDelete(tempPath);
                throw;
            }
            finally
            {
                base.Dispose(disposing);
            }
        }
    }
}
