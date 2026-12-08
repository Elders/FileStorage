using Azure.Storage.Blobs;

namespace FileStorage.Azure
{
    internal static class AzureBlobClientFactory
    {
        internal static BlobContainerClient CreateContainerClient(AzureStorageOptions options)
        {
            return new BlobServiceClient(options.ConnectionString, CreateClientOptions(options)).GetBlobContainerClient(options.Container);
        }

        internal static BlobClientOptions CreateClientOptions(AzureStorageOptions options)
        {
            var clientOptions = new BlobClientOptions();

            if (options.MaxRetries.HasValue)
                clientOptions.Retry.MaxRetries = options.MaxRetries.Value;
            if (options.RetryDelay.HasValue)
                clientOptions.Retry.Delay = options.RetryDelay.Value;
            if (options.RetryMode.HasValue)
                clientOptions.Retry.Mode = options.RetryMode.Value;

            return clientOptions;
        }
    }
}
