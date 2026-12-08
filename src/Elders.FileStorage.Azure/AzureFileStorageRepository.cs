using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;
using Azure.Storage.Sas;

namespace FileStorage.Azure
{
    public class AzureFileStorageRepository : IFileStorageRepository
    {
        static readonly Regex MetadataKey = new Regex("^[A-Za-z_][A-Za-z0-9_]*$");

        readonly AzureStorageOptions options;
        readonly IFileGenerator generator;
        readonly AzureCacheControlExpiration cacheControl;

        public AzureFileStorageRepository(AzureStorageOptions options, IFileGenerator generator)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (generator is null) throw new ArgumentNullException(nameof(generator));

            options.Validate();

            this.options = options;
            this.generator = generator;
            cacheControl = new AzureCacheControlExpiration(options.CacheControlExpiration);
            Container = AzureBlobClientFactory.CreateContainerClient(options);
        }

        internal BlobContainerClient Container { get; }

        public Task EnsureContainerExistsAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(token => Container.CreateIfNotExistsAsync(cancellationToken: token), cancellationToken);
        }

        public Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (data is null) throw new ArgumentNullException(nameof(data));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            var blob = Container.GetBlobClient(GetKey(fileName, format));
            var uploadOptions = new BlobUploadOptions
            {
                HttpHeaders = CreateHeaders(data),
                Metadata = ToMetadata(metaInfo)
            };

            return RunAsync(token => blob.UploadAsync(BinaryData.FromBytes(data), uploadOptions, token), cancellationToken);
        }

        public Task<IFile> DownloadAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var blob = Container.GetBlobClient(GetKey(fileName, format));

            return RunAsync<IFile>(async token =>
            {
                try
                {
                    var result = await blob.DownloadContentAsync(token).ConfigureAwait(false);
                    return new LocalFile(result.Value.Content.ToArray(), fileName);
                }
                catch (RequestFailedException ex) when (ex.ErrorCode == BlobErrorCode.BlobNotFound)
                {
                    return null;
                }
            }, cancellationToken);
        }

        public Task<bool> FileExistsAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var blob = Container.GetBlobClient(GetKey(fileName, format));

            return RunAsync(async token => (await blob.ExistsAsync(token).ConfigureAwait(false)).Value, cancellationToken);
        }

        public Task<string> GetFileUriAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var blob = Container.GetBlobClient(GetKey(fileName, format));
            var uri = blob.Uri;

            if (options.UrlTtlInSeconds > 0)
            {
                if (blob.CanGenerateSasUri == false)
                    throw new InvalidOperationException("Generating links with an expiry requires a connection string with an account key.");

                uri = blob.GenerateSasUri(BlobSasPermissions.Read, DateTimeOffset.UtcNow.AddSeconds(options.UrlTtlInSeconds));
            }

            if (string.IsNullOrWhiteSpace(options.CdnUrl))
                return Task.FromResult(uri.AbsoluteUri);

            return Task.FromResult(options.CdnUrl.TrimEnd('/') + uri.AbsolutePath + uri.Query);
        }

        public Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original")
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            var blob = Container.GetBlockBlobClient(GetKey(fileName, format));
            return new AzureFileStorageStream(blob, ToMetadata(metaInfo), CreateHeaders, options.OperationTimeout);
        }

        public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var blobs = generator.Formats.Select(format => Container.GetBlobClient(GetKey(fileName, format.Name))).ToList();

            return RunAsync(token => Task.WhenAll(blobs.Select(blob => blob.DeleteIfExistsAsync(cancellationToken: token))), cancellationToken);
        }

        internal BlobHttpHeaders CreateHeaders(byte[] data)
        {
            return new BlobHttpHeaders { ContentType = data.GetMimeType(), CacheControl = cacheControl.CacheControlHeader };
        }

        internal static IDictionary<string, string> ToMetadata(IEnumerable<FileMeta> metaInfo)
        {
            var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var meta in metaInfo)
            {
                var key = ToAscii(meta.Key);
                if (MetadataKey.IsMatch(key))
                    metadata[key] = ToAscii(meta.Value);
            }
            return metadata;
        }

        internal async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
        {
            if (options.OperationTimeout.HasValue == false)
                return await operation(cancellationToken).ConfigureAwait(false);

            using (var timeout = new CancellationTokenSource(options.OperationTimeout.Value))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
            {
                try
                {
                    return await operation(linked.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (timeout.IsCancellationRequested && cancellationToken.IsCancellationRequested == false)
                {
                    throw new TimeoutException($"The storage call did not complete within {options.OperationTimeout.Value}.", ex);
                }
            }
        }

        static string ToAscii(string value)
        {
            var ascii = Encoding.ASCII.GetString(Encoding.ASCII.GetBytes(value ?? string.Empty)).ToCharArray();
            for (var i = 0; i < ascii.Length; i++)
            {
                if (char.IsControl(ascii[i]))
                    ascii[i] = '?';
            }
            return new string(ascii);
        }

        static string GetKey(string fileName, string format)
        {
            return format + "/" + fileName;
        }
    }
}
