using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Azure;
using Azure.Storage.Blobs;
using FileStorage.Azure;
using Xunit;

namespace FileStorage.Tests.Azure
{
    [CollectionDefinition(Name)]
    public class AzuriteCollection : ICollectionFixture<AzuriteFixture>
    {
        public const string Name = "Azurite";
    }

    public sealed class AzuriteFixture : IAsyncLifetime
    {
        const string DevKey = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";
        const string DockerCommand = "docker run -d --rm --name filestorage-azurite -p 10000:10000 mcr.microsoft.com/azure-storage/azurite azurite-blob --blobHost 0.0.0.0 --skipApiVersionCheck --loose";

        readonly List<string> containers = new List<string>();

        public string ConnectionString { get; } =
            Environment.GetEnvironmentVariable("FILESTORAGE_AZURITE")
            ?? $"DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey={DevKey};BlobEndpoint=http://127.0.0.1:10000/devstoreaccount1;";

        public string UnreachableConnectionString { get; } =
            $"DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey={DevKey};BlobEndpoint=http://127.0.0.1:1/devstoreaccount1;";

        public async ValueTask InitializeAsync()
        {
            try
            {
                await new BlobServiceClient(ConnectionString).GetPropertiesAsync();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Azurite is not reachable. Start it with: {DockerCommand}", ex);
            }
        }

        public async ValueTask DisposeAsync()
        {
            var service = new BlobServiceClient(ConnectionString);
            foreach (var name in containers)
                await service.GetBlobContainerClient(name).DeleteIfExistsAsync();
        }

        public AzureStorageOptions CreateOptions(Action<AzureStorageOptions> configure = null)
        {
            var name = "t-" + Guid.NewGuid().ToString("N");
            containers.Add(name);
            var options = new AzureStorageOptions { ConnectionString = ConnectionString, Container = name };
            configure?.Invoke(options);
            return options;
        }

        public async Task<AzureFileStorageRepository> CreateRepositoryAsync(Action<AzureStorageOptions> configure = null, IFileGenerator generator = null)
        {
            var repository = new AzureFileStorageRepository(CreateOptions(configure), generator ?? new FileGenerator());
            await repository.EnsureContainerExistsAsync();
            return repository;
        }

        public AzureFileStorageRepository CreateUnreachableRepository(Action<AzureStorageOptions> configure = null)
        {
            return new AzureFileStorageRepository(CreateOptions(o =>
            {
                o.ConnectionString = UnreachableConnectionString;
                configure?.Invoke(o);
            }), new FileGenerator());
        }

        public BlobContainerClient GetContainer(AzureFileStorageRepository repository)
        {
            return new BlobServiceClient(ConnectionString).GetBlobContainerClient(repository.Container.Name);
        }

        public static void AssertStorageFailure(Exception exception)
        {
            if (exception is RequestFailedException)
                return;

            var aggregate = Assert.IsType<AggregateException>(exception);
            Assert.All(aggregate.InnerExceptions, inner => Assert.IsType<RequestFailedException>(inner));
        }
    }
}
