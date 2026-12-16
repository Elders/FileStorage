using System.Collections.Generic;
using System.IO;
using System.Net.Mime;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace FileStorage.AspNetCore
{
    public static class FileStorageEndpointRouteBuilderExtensions
    {
        /// <summary>
        /// Maps a POST endpoint that stores every file of a <c>multipart/form-data</c> request with the registered <see cref="IFileStorageRepository"/>
        /// and returns the stored files. Requests that are not <c>multipart/form-data</c> get 415.
        /// </summary>
        public static RouteHandlerBuilder MapFileUpload(this IEndpointRouteBuilder endpoints, string pattern, FileUploadOptions options = null)
        {
            return endpoints.MapPost(pattern, async (HttpRequest request, IFileStorageRepository repository, CancellationToken cancellationToken) =>
                {
                    try
                    {
                        var result = await request.SaveFilesAsync(repository, options, cancellationToken: cancellationToken).ConfigureAwait(false);
                        return Results.Ok(result.Files);
                    }
                    catch (InvalidDataException ex)
                    {
                        return Results.Problem(ex.Message, statusCode: StatusCodes.Status415UnsupportedMediaType);
                    }
                })
                .Accepts<IFormFileCollection>(MediaTypeNames.Multipart.FormData)
                .Produces<IReadOnlyList<StoredFile>>()
                .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        }

        /// <summary>
        /// Maps a GET endpoint that returns a stored file, or 404. The pattern must contain a <c>fileName</c> route parameter,
        /// for example <c>/files/{**fileName}</c>; the format comes from the <c>format</c> query parameter and defaults to the original.
        /// With <c>redirect</c> set, it redirects to the storage link instead of returning the bytes.
        /// </summary>
        public static RouteHandlerBuilder MapFileDownload(this IEndpointRouteBuilder endpoints, string pattern, bool redirect = false)
        {
            return endpoints.MapGet(pattern, (string fileName, IFileStorageRepository repository, CancellationToken cancellationToken, [FromQuery] string format = "original") =>
                    redirect
                        ? FileStorageResults.RedirectAsync(repository, fileName, format, cancellationToken)
                        : FileStorageResults.DownloadAsync(repository, fileName, format, cancellationToken: cancellationToken))
                .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
                .Produces(StatusCodes.Status404NotFound);
        }
    }
}
