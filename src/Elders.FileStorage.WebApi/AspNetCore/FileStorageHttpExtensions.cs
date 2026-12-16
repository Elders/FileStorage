using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace FileStorage.AspNetCore
{
    public static class FileStorageHttpExtensions
    {
        /// <summary>
        /// Reads a <c>multipart/form-data</c> request section by section and stores every file without buffering the request.
        /// Throws <see cref="InvalidDataException"/> when the request is not <c>multipart/form-data</c>.
        /// With <see cref="FileUploadOptions.GenerateFormats"/>, a null generator falls back to the <see cref="IFileGenerator"/> registered in the request services.
        /// </summary>
        public static async Task<FileUploadResult> SaveFilesAsync(this HttpRequest request, IFileStorageRepository repository, FileUploadOptions options = null, IFileGenerator generator = null, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));
            if (repository is null) throw new ArgumentNullException(nameof(repository));

            if (options?.GenerateFormats == true)
                generator = generator ?? request.HttpContext.RequestServices?.GetService<IFileGenerator>();

            var boundary = GetBoundary(request.ContentType);
            var reader = new MultipartReader(boundary, request.Body);
            var files = new List<StoredFile>();
            var form = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            MultipartSection section;
            while ((section = await reader.ReadNextSectionAsync(cancellationToken).ConfigureAwait(false)) != null)
            {
                if (ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) == false)
                    continue;

                var fieldName = HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? string.Empty;

                if (disposition.IsFileDisposition())
                {
                    var sourceName = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                    files.Add(await FileStorageUploader.StoreAsync(section.Body, sourceName, fieldName, repository, options, generator, cancellationToken).ConfigureAwait(false));
                }
                else if (disposition.IsFormDisposition())
                {
                    using (var text = new StreamReader(section.Body, Encoding.UTF8))
                    {
                        if (form.TryGetValue(fieldName, out var values) == false)
                            form[fieldName] = values = new List<string>();
                        values.Add(await text.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
                    }
                }
            }

            return new FileUploadResult(files, form.ToDictionary(field => field.Key, field => field.Value.ToArray()));
        }

        /// <summary>Stores the file. A generator is required when <see cref="FileUploadOptions.GenerateFormats"/> is set.</summary>
        public static Task<StoredFile> SaveAsync(this IFormFile file, IFileStorageRepository repository, FileUploadOptions options = null, IFileGenerator generator = null, CancellationToken cancellationToken = default)
        {
            if (file is null) throw new ArgumentNullException(nameof(file));
            if (repository is null) throw new ArgumentNullException(nameof(repository));

            return SaveCoreAsync(file, repository, options, generator, cancellationToken);
        }

        /// <summary>Stores the file. A generator is required when <see cref="FileUploadOptions.GenerateFormats"/> is set.</summary>
        public static async Task<IReadOnlyList<StoredFile>> SaveAsync(this IFormFileCollection files, IFileStorageRepository repository, FileUploadOptions options = null, IFileGenerator generator = null, CancellationToken cancellationToken = default)
        {
            if (files is null) throw new ArgumentNullException(nameof(files));
            if (repository is null) throw new ArgumentNullException(nameof(repository));

            var stored = new List<StoredFile>();
            foreach (var file in files)
                stored.Add(await SaveCoreAsync(file, repository, options, generator, cancellationToken).ConfigureAwait(false));
            return stored;
        }

        static async Task<StoredFile> SaveCoreAsync(IFormFile file, IFileStorageRepository repository, FileUploadOptions options, IFileGenerator generator, CancellationToken cancellationToken)
        {
            using (var body = file.OpenReadStream())
                return await FileStorageUploader.StoreAsync(body, file.FileName, file.Name, repository, options, generator, cancellationToken).ConfigureAwait(false);
        }

        static string GetBoundary(string contentType)
        {
            if (MediaTypeHeaderValue.TryParse(contentType, out var mediaType) == false
                || string.Equals(mediaType.MediaType.Value, MediaTypeNames.Multipart.FormData, StringComparison.OrdinalIgnoreCase) == false)
                throw new InvalidDataException("The request is not multipart/form-data.");

            var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
            if (string.IsNullOrWhiteSpace(boundary))
                throw new InvalidDataException("The multipart boundary is missing.");

            return boundary;
        }
    }
}
