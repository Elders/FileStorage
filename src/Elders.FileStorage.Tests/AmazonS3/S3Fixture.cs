using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Amazon.S3;
using Amazon.S3.Model;
using FileStorage.AmazonS3;
using Xunit;

namespace FileStorage.Tests.AmazonS3
{
    [CollectionDefinition(Name)]
    public class S3Collection : ICollectionFixture<S3Fixture>
    {
        public const string Name = "S3";
    }

    public sealed class S3Fixture : IAsyncLifetime
    {
        const string DockerCommand = "docker run -d --rm --name filestorage-moto -p 5000:5000 motoserver/moto";

        readonly List<AmazonS3FileStorageRepository> repositories = new List<AmazonS3FileStorageRepository>();

        public string ServiceUrl { get; } = Environment.GetEnvironmentVariable("FILESTORAGE_S3") ?? "http://127.0.0.1:5000";

        public async ValueTask InitializeAsync()
        {
            try
            {
                await new AmazonS3FileStorageRepository(CreateOptions(), new FileGenerator()).Client.ListBucketsAsync();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"The S3 emulator is not reachable at {ServiceUrl}. Start it with: {DockerCommand}", ex);
            }
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var repository in repositories)
            {
                try
                {
                    var objects = await repository.Client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = repository.BucketName });
                    foreach (var item in objects.S3Objects ?? new List<S3Object>())
                        await repository.Client.DeleteObjectAsync(repository.BucketName, item.Key);
                    await repository.Client.DeleteBucketAsync(repository.BucketName);
                }
                catch (AmazonS3Exception)
                {
                }
            }
        }

        public AmazonS3StorageOptions CreateOptions(Action<AmazonS3StorageOptions> configure = null)
        {
            var options = new AmazonS3StorageOptions
            {
                BucketName = "t-" + Guid.NewGuid().ToString("N"),
                ServiceUrl = ServiceUrl,
                ForcePathStyle = true,
                AccessKey = "test",
                SecretKey = "test",
            };
            configure?.Invoke(options);
            return options;
        }

        public async Task<AmazonS3FileStorageRepository> CreateRepositoryAsync(Action<AmazonS3StorageOptions> configure = null, IFileGenerator generator = null)
        {
            var repository = new AmazonS3FileStorageRepository(CreateOptions(configure), generator ?? new FileGenerator());
            repositories.Add(repository);
            await repository.EnsureBucketExistsAsync();
            return repository;
        }

        public AmazonS3FileStorageRepository CreateUnreachableRepository(Action<AmazonS3StorageOptions> configure = null)
        {
            return new AmazonS3FileStorageRepository(CreateOptions(o =>
            {
                o.ServiceUrl = "http://127.0.0.1:1";
                o.MaxRetries = 0;
                configure?.Invoke(o);
            }), new FileGenerator());
        }
    }
}
