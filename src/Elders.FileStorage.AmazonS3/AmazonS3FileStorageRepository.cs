using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Amazon;
using Amazon.CloudFront;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using FileStorage.Extensions;

namespace FileStorage.AmazonS3
{
    public class AmazonS3FileStorageRepository : IFileStorageRepository
    {
        static readonly Regex MetadataKey = new Regex("^[A-Za-z0-9_][A-Za-z0-9_-]*$");

        readonly AmazonS3StorageOptions options;
        readonly IFileGenerator generator;
        readonly string cacheControl;

        public AmazonS3FileStorageRepository(AmazonS3StorageOptions options, IFileGenerator generator)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (generator is null) throw new ArgumentNullException(nameof(generator));

            options.Validate();

            this.options = options;
            this.generator = generator;
            cacheControl = $"public, max-age={options.CacheControlExpiration}";
            Client = CreateClient(options);
        }

        internal IAmazonS3 Client { get; }

        internal string BucketName => options.BucketName;

        /// <summary>Creates the bucket when it does not exist.</summary>
        public Task EnsureBucketExistsAsync(CancellationToken cancellationToken = default)
        {
            var request = new PutBucketRequest { BucketName = options.BucketName };
            if (string.IsNullOrWhiteSpace(options.Region) == false && options.Region != "us-east-1")
                request.PutBucketConfiguration = new PutBucketConfiguration { LocationConstraint = new BucketLocationConstraint(options.Region) };

            return RunAsync<bool>(async token =>
            {
                try
                {
                    await Client.PutBucketAsync(request, token).ConfigureAwait(false);
                }
                catch (BucketAlreadyOwnedByYouException)
                {
                    // Outside us-east-1, S3 rejects creating a bucket you already own.
                }
                return true;
            }, cancellationToken);
        }

        public Task UploadAsync(string fileName, byte[] data, IEnumerable<FileMeta> metaInfo, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (data is null) throw new ArgumentNullException(nameof(data));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            var metadata = ToMetadata(metaInfo);

            return RunAsync(token =>
            {
                var request = new PutObjectRequest
                {
                    BucketName = options.BucketName,
                    Key = GetKey(fileName, format),
                    InputStream = new MemoryStream(data, writable: false),
                    ContentType = data.GetMimeType(),
                };
                request.Headers.CacheControl = cacheControl;
                foreach (var meta in metadata)
                    request.Metadata.Add(meta.Key, meta.Value);

                return Client.PutObjectAsync(request, token);
            }, cancellationToken);
        }

        public Task<IFile> DownloadAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var key = GetKey(fileName, format);

            return RunAsync<IFile>(async token =>
            {
                try
                {
                    using (var response = await Client.GetObjectAsync(options.BucketName, key, token).ConfigureAwait(false))
                        return new LocalFile(await response.ResponseStream.ToByteArrayAsync(token).ConfigureAwait(false), fileName);
                }
                catch (AmazonS3Exception ex) when (ex.ErrorCode == "NoSuchKey")
                {
                    return null;
                }
            }, cancellationToken);
        }

        public Task<bool> FileExistsAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var key = GetKey(fileName, format);

            return RunAsync(async token =>
            {
                try
                {
                    await Client.GetObjectMetadataAsync(options.BucketName, key, token).ConfigureAwait(false);
                    return true;
                }
                catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
                {
                    return false;
                }
            }, cancellationToken);
        }

        public async Task<string> GetFileUriAsync(string fileName, string format = "original", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var key = GetKey(fileName, format);
            var expires = DateTime.UtcNow.AddSeconds(options.UrlTtlInSeconds);

            if (string.IsNullOrWhiteSpace(options.CdnUrl) == false)
            {
                var cdnUrl = options.CdnUrl.TrimEnd('/') + "/" + EscapeKey(key);
                if (options.UrlTtlInSeconds == 0 || options.SignsCdnLinks == false)
                    return cdnUrl;

                using (var privateKey = new StringReader(options.CloudFrontPrivateKey))
                    return AmazonCloudFrontUrlSigner.GetCannedSignedURL(cdnUrl, privateKey, options.CloudFrontKeyPairId, expires);
            }

            if (options.UrlTtlInSeconds > 0)
            {
                var request = new GetPreSignedUrlRequest
                {
                    BucketName = options.BucketName,
                    Key = key,
                    Expires = expires,
                    Verb = HttpVerb.GET,
                    Protocol = GetEndpoint().Scheme == Uri.UriSchemeHttp ? Protocol.HTTP : Protocol.HTTPS,
                };
                return await Client.GetPreSignedURLAsync(request).ConfigureAwait(false);
            }

            return GetObjectUrl(key);
        }

        public Stream GetStream(string fileName, IEnumerable<FileMeta> metaInfo, string format = "original")
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (metaInfo is null) throw new ArgumentNullException(nameof(metaInfo));

            return new AmazonS3FileStorageStream(this, GetKey(fileName, format), ToMetadata(metaInfo));
        }

        public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentNullException(nameof(fileName));

            var keys = generator.Formats.Select(format => new KeyVersion { Key = GetKey(fileName, format.Name) }).ToList();

            return RunAsync(token => Client.DeleteObjectsAsync(new DeleteObjectsRequest { BucketName = options.BucketName, Objects = keys, Quiet = true }, token), cancellationToken);
        }

        internal string CacheControl => cacheControl;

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

        internal static IDictionary<string, string> ToMetadata(IEnumerable<FileMeta> metaInfo)
        {
            var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var meta in metaInfo)
            {
                var key = ToAscii(meta.Key);
                if (MetadataKey.IsMatch(key))
                    metadata[key.ToLowerInvariant()] = ToAscii(meta.Value);
            }
            return metadata;
        }

        string GetObjectUrl(string key)
        {
            var endpoint = GetEndpoint();

            if (options.ForcePathStyle)
                return $"{endpoint.Scheme}://{endpoint.Authority}/{options.BucketName}/{EscapeKey(key)}";

            return $"{endpoint.Scheme}://{options.BucketName}.{endpoint.Authority}/{EscapeKey(key)}";
        }

        Uri GetEndpoint()
        {
            if (string.IsNullOrWhiteSpace(options.ServiceUrl) == false)
                return new Uri(options.ServiceUrl);

            return new Uri($"https://s3.{options.Region}.amazonaws.com");
        }

        static IAmazonS3 CreateClient(AmazonS3StorageOptions options)
        {
            var config = new AmazonS3Config { ForcePathStyle = options.ForcePathStyle };

            if (string.IsNullOrWhiteSpace(options.ServiceUrl))
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
            }
            else
            {
                config.ServiceURL = options.ServiceUrl;
                config.AuthenticationRegion = string.IsNullOrWhiteSpace(options.Region) ? "us-east-1" : options.Region;
            }

            if (options.MaxRetries.HasValue)
                config.MaxErrorRetry = options.MaxRetries.Value;

            if (string.IsNullOrWhiteSpace(options.AccessKey))
                return new AmazonS3Client(config);

            return new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), config);
        }

        static string EscapeKey(string key)
        {
            return string.Join("/", key.Split('/').Select(Uri.EscapeDataString));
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
