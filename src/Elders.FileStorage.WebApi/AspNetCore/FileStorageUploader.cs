using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FileStorage.Extensions;
using FileStorage.FileFormats;

namespace FileStorage.AspNetCore
{
    static class FileStorageUploader
    {
        const int BufferSize = 81_920;
        const int MimeSampleSize = 100;

        internal static async Task<StoredFile> StoreAsync(Stream body, string sourceName, string fieldName, IFileStorageRepository repository, FileUploadOptions options, IFileGenerator generator, CancellationToken cancellationToken)
        {
            options = options ?? new FileUploadOptions();
            var fileName = options.FileNameFactory?.Invoke(sourceName) ?? Guid.NewGuid().ToString();
            if (string.IsNullOrWhiteSpace(fileName))
                throw new InvalidOperationException("The file name factory returned an empty name.");

            var metas = new List<FileMeta> { new FileMeta("SourceName", sourceName ?? string.Empty) };

            if (options.GenerateFormats)
            {
                if (generator is null)
                    throw new ArgumentNullException(nameof(generator), "Generating formats requires an IFileGenerator.");

                var data = await body.ToByteArrayAsync(cancellationToken).ConfigureAwait(false);
                await repository.UploadAsync(fileName, data, metas, Original.FormatName, cancellationToken).ConfigureAwait(false);

                foreach (var format in generator.Formats)
                {
                    if (format.Name == Original.FormatName)
                        continue;

                    var generated = format.Generate(data);
                    if (generated.Success == false)
                        throw new InvalidOperationException($"Generating format '{format.Name}' failed: {generated.Error}");

                    await repository.UploadAsync(fileName, generated.Data, metas, format.Name, cancellationToken).ConfigureAwait(false);
                }

                return new StoredFile(fileName, sourceName, fieldName, data.GetMimeType(), data.LongLength);
            }

            var target = repository.GetStream(fileName, metas);
            byte[] sample;
            long length;
            try
            {
                (sample, length) = await CopyAsync(body, target, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await DiscardAsync(target, fileName, repository).ConfigureAwait(false);
                throw;
            }

            target.Dispose();
            return new StoredFile(fileName, sourceName, fieldName, sample.GetMimeType(), length);
        }

        static async Task DiscardAsync(Stream target, string fileName, IFileStorageRepository repository)
        {
            try
            {
                target.Dispose();
                await repository.DeleteAsync(fileName, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The upload error is rethrown by the caller; a cleanup error must not replace it.
            }
        }

        static async Task<(byte[] Sample, long Length)> CopyAsync(Stream source, Stream target, CancellationToken cancellationToken)
        {
            var buffer = new byte[BufferSize];
            var sample = new MemoryStream();
            long length = 0;
            int read;

            while ((read = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (sample.Length < MimeSampleSize)
                    sample.Write(buffer, 0, (int)Math.Min(read, MimeSampleSize - sample.Length));

                await target.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                length += read;
            }

            return (sample.ToArray(), length);
        }
    }
}
