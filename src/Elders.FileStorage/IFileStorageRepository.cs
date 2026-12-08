using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FileStorage
{
    public interface IFileStorageRepository
    {
        /// <summary>Replaces an existing file with the same name and format.</summary>
        Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", CancellationToken cancellationToken = default);

        /// <summary>Returns <c>null</c> when the file does not exist.</summary>
        Task<IFile> DownloadAsync(string fileName, string format = "original", CancellationToken cancellationToken = default);

        Task<string> GetFileUriAsync(string fileName, string format = "original", CancellationToken cancellationToken = default);

        Task<bool> FileExistsAsync(string fileName, string format = "original", CancellationToken cancellationToken = default);

        Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original");

        /// <summary>Removes the file in every format registered in the <see cref="IFileGenerator"/>. Succeeds when the file does not exist.</summary>
        Task DeleteAsync(string fileName, CancellationToken cancellationToken = default);
    }
}
