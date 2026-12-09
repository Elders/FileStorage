using System;
using System.Diagnostics;
using System.Threading.Tasks;
using FileStorage.Azure;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Azure
{
    [Collection(AzuriteCollection.Name)]
    public class AzureConstructionTests
    {
        readonly AzuriteFixture azurite;

        public AzureConstructionTests(AzuriteFixture azurite) => this.azurite = azurite;

        [Fact]
        public void Constructing_with_unreachable_storage_does_not_throw_or_block()
        {
            var watch = Stopwatch.StartNew();

            azurite.CreateUnreachableRepository();

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"took {watch.Elapsed}");
        }

        [Fact]
        public void Validate_rejects_missing_connection_string()
        {
            var options = new AzureStorageOptions { Container = "files" };

            var error = Assert.ThrowsAny<ArgumentException>(() => options.Validate());

            Assert.Equal(nameof(AzureStorageOptions.ConnectionString), error.ParamName);
        }

        [Fact]
        public void Validate_rejects_bad_container_name()
        {
            var options = new AzureStorageOptions { ConnectionString = azurite.ConnectionString, Container = "Bad_Name" };

            var error = Assert.ThrowsAny<ArgumentException>(() => options.Validate());

            Assert.Equal(nameof(AzureStorageOptions.Container), error.ParamName);
        }

        [Fact]
        public void Validate_rejects_cache_control_below_300()
        {
            var options = new AzureStorageOptions { ConnectionString = azurite.ConnectionString, Container = "files", CacheControlExpiration = 299 };

            var error = Assert.ThrowsAny<ArgumentException>(() => options.Validate());

            Assert.Equal(nameof(AzureStorageOptions.CacheControlExpiration), error.ParamName);
        }

        [Fact]
        public async Task EnsureContainerExists_creates_container()
        {
            var repository = await azurite.CreateRepositoryAsync();

            Assert.True((await azurite.GetContainer(repository).ExistsAsync(cancellationToken: Ct)).Value);
        }
    }
}
