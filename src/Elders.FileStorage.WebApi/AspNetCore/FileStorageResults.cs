using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace FileStorage.AspNetCore
{
    /// <summary>Results for minimal API handlers and controller actions.</summary>
    public static class FileStorageResults
    {
        /// <summary>The file bytes with the detected content type, or 404 when the file does not exist.</summary>
        public static async Task<IResult> DownloadAsync(IFileStorageRepository repository, string fileName, string format = "original", string downloadName = null, CancellationToken cancellationToken = default)
        {
            if (repository is null) throw new ArgumentNullException(nameof(repository));

            var file = await repository.DownloadAsync(fileName, format, cancellationToken).ConfigureAwait(false);
            if (file is null)
                return Results.NotFound();

            return Results.Bytes(file.Data, file.Data.GetMimeType(), downloadName);
        }

        /// <summary>A redirect to the storage link of the file, or 404 when the file does not exist.</summary>
        public static async Task<IResult> RedirectAsync(IFileStorageRepository repository, string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (repository is null) throw new ArgumentNullException(nameof(repository));

            if (await repository.FileExistsAsync(fileName, format, cancellationToken).ConfigureAwait(false) == false)
                return Results.NotFound();

            return Results.Redirect(await repository.GetFileUriAsync(fileName, format, cancellationToken).ConfigureAwait(false));
        }
    }
}
