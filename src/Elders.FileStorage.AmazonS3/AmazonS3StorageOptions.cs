using System;
using System.Text.RegularExpressions;

namespace FileStorage.AmazonS3
{
    public class AmazonS3StorageOptions
    {
        static readonly Regex BucketNamePattern = new Regex(@"^(?!-)(?!\.)(?!.*\.\.)[a-z0-9.-]{3,63}(?<!-)(?<!\.)$");

        public string BucketName { get; set; }

        /// <summary>AWS region, for example <c>eu-west-1</c>. Required unless <see cref="ServiceUrl"/> is set.</summary>
        public string Region { get; set; }

        /// <summary>Endpoint of an S3-compatible service. When not set, the AWS endpoint of <see cref="Region"/> is used.</summary>
        public string ServiceUrl { get; set; }

        /// <summary>Addresses objects as <c>endpoint/bucket/key</c> instead of <c>bucket.endpoint/key</c>.</summary>
        public bool ForcePathStyle { get; set; }

        /// <summary>When neither key is set, the AWS default credential chain applies.</summary>
        public string AccessKey { get; set; }

        public string SecretKey { get; set; }

        /// <summary>Lifetime of signed links. 0 means links are not signed.</summary>
        public uint UrlTtlInSeconds { get; set; } = 0;

        public uint CacheControlExpiration { get; set; } = 259200;

        /// <summary>Base URL of a CDN such as CloudFront whose origin is the bucket. Links use it in place of the bucket URL.</summary>
        public string CdnUrl { get; set; }

        /// <summary>CloudFront key pair id used to sign CDN links when <see cref="UrlTtlInSeconds"/> is greater than 0.</summary>
        public string CloudFrontKeyPairId { get; set; }

        /// <summary>PEM encoded RSA private key of <see cref="CloudFrontKeyPairId"/>.</summary>
        public string CloudFrontPrivateKey { get; set; }

        /// <summary>When not set, the AWS SDK default applies.</summary>
        public int? MaxRetries { get; set; }

        /// <summary>Maximum total time of one call, retries included. Exceeding it throws <see cref="TimeoutException"/>.</summary>
        public TimeSpan? OperationTimeout { get; set; }

        internal bool SignsCdnLinks => string.IsNullOrWhiteSpace(CloudFrontKeyPairId) == false;

        public void Validate()
        {
            if (BucketName is null || BucketNamePattern.IsMatch(BucketName) == false)
                throw new ArgumentException($"'{BucketName}' is not a valid S3 bucket name. See https://docs.aws.amazon.com/AmazonS3/latest/userguide/bucketnamingrules.html", nameof(BucketName));

            if (string.IsNullOrWhiteSpace(Region) && string.IsNullOrWhiteSpace(ServiceUrl))
                throw new ArgumentException("A region or a service URL is required.", nameof(Region));

            if (string.IsNullOrWhiteSpace(ServiceUrl) == false && IsHttpUrl(ServiceUrl) == false)
                throw new ArgumentException($"'{ServiceUrl}' is not an absolute http or https URL.", nameof(ServiceUrl));

            if (string.IsNullOrWhiteSpace(AccessKey) != string.IsNullOrWhiteSpace(SecretKey))
                throw new ArgumentException("Set both the access key and the secret key, or neither.", nameof(AccessKey));

            if (CacheControlExpiration < 300)
                throw new ArgumentException("Cache control expiration must be at least 300 seconds.", nameof(CacheControlExpiration));

            if (string.IsNullOrWhiteSpace(CdnUrl) == false && IsHttpUrl(CdnUrl) == false)
                throw new ArgumentException($"'{CdnUrl}' is not an absolute http or https URL.", nameof(CdnUrl));

            if (string.IsNullOrWhiteSpace(CloudFrontKeyPairId) != string.IsNullOrWhiteSpace(CloudFrontPrivateKey))
                throw new ArgumentException("Set both the CloudFront key pair id and the private key, or neither.", nameof(CloudFrontKeyPairId));

            if (SignsCdnLinks && string.IsNullOrWhiteSpace(CdnUrl))
                throw new ArgumentException("Signing CloudFront links requires a CDN URL.", nameof(CdnUrl));

            if (string.IsNullOrWhiteSpace(CdnUrl) == false && UrlTtlInSeconds > 0 && SignsCdnLinks == false)
                throw new ArgumentException("Links with an expiry through a CDN require a CloudFront key pair id and private key.", nameof(CloudFrontKeyPairId));
        }

        static bool IsHttpUrl(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }
    }
}
