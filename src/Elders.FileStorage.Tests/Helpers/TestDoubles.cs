using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FileStorage.FileFormats;

namespace FileStorage.Tests.Helpers
{
    /// <summary>A second format that stores the original bytes unchanged under the name "copy".</summary>
    public sealed class CopyFormat : IFileFormat
    {
        public string Name => "copy";

        public FIleGenerateResponse Generate(byte[] data) => new FIleGenerateResponse(true, data, string.Empty);
    }

    /// <summary>A repository whose uploads always fail, to prove failures reach the caller.</summary>
    public sealed class FailingUploadRepository : IFileStorageRepository
    {
        public Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", CancellationToken cancellationToken = default)
            => Task.FromException(new IOException("boom"));

        public Task<IFile> DownloadAsync(string fileName, string format = "original", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> GetFileUriAsync(string fileName, string format = "original", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> FileExistsAsync(string fileName, string format = "original", CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original") => throw new NotSupportedException();
        public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
