using System;
using System.Text.RegularExpressions;
using Azure.Core;

namespace FileStorage.Azure
{
    public class AzureStorageOptions
    {
        static readonly Regex ContainerName = new Regex("^(?!-)(?!.*--)[a-z0-9-]{3,63}(?<!-)$");

        public string ConnectionString { get; set; }

        public string Container { get; set; }

        /// <summary>Lifetime of the read-only SAS added to links. 0 means links carry no SAS.</summary>
        public uint UrlTtlInSeconds { get; set; } = 0;

        public uint CacheControlExpiration { get; set; } = 259200;

        public string CdnUrl { get; set; }

        /// <summary>When not set, the Azure SDK default applies.</summary>
        public int? MaxRetries { get; set; }

        /// <summary>When not set, the Azure SDK default applies.</summary>
        public TimeSpan? RetryDelay { get; set; }

        /// <summary>When not set, the Azure SDK default applies.</summary>
        public RetryMode? RetryMode { get; set; }

        /// <summary>Maximum total time of one call, retries included. Exceeding it throws <see cref="TimeoutException"/>.</summary>
        public TimeSpan? OperationTimeout { get; set; }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(ConnectionString))
                throw new ArgumentException("A storage connection string is required.", nameof(ConnectionString));

            if (Container is null || ContainerName.IsMatch(Container) == false)
                throw new ArgumentException($"'{Container}' is not a valid Azure container name. See https://learn.microsoft.com/rest/api/storageservices/naming-and-referencing-containers--blobs--and-metadata", nameof(Container));

            if (CacheControlExpiration < 300)
                throw new ArgumentException("Cache control expiration must be at least 300 seconds.", nameof(CacheControlExpiration));
        }
    }
}
