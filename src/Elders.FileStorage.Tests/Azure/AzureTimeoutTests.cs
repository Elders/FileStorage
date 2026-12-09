using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Azure.Core;
using Azure.Storage.Blobs;
using FileStorage.Azure;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Azure
{
    [Collection(AzuriteCollection.Name)]
    public class AzureTimeoutTests
    {
        static readonly List<FileMeta> NoMeta = new List<FileMeta>();
        readonly AzuriteFixture azurite;

        public AzureTimeoutTests(AzuriteFixture azurite) => this.azurite = azurite;

        static void SiteSettings(AzureStorageOptions o)
        {
            o.MaxRetries = 2;
            o.RetryDelay = TimeSpan.FromSeconds(1);
            o.RetryMode = RetryMode.Fixed;
            o.OperationTimeout = TimeSpan.FromSeconds(60);
        }

        [Fact]
        public async Task Upload_when_down_throws()
        {
            var repository = azurite.CreateUnreachableRepository(SiteSettings);
            var watch = Stopwatch.StartNew();

            var error = await Record.ExceptionAsync(() => repository.UploadAsync("a.bin", new byte[] { 1 }, NoMeta, cancellationToken: Ct));

            AzuriteFixture.AssertStorageFailure(error);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"took {watch.Elapsed}");
        }

        [Fact]
        public async Task Delete_when_down_throws()
        {
            var repository = azurite.CreateUnreachableRepository(SiteSettings);

            AzuriteFixture.AssertStorageFailure(await Record.ExceptionAsync(() => repository.DeleteAsync("a.bin", cancellationToken: Ct)));
        }

        [Fact]
        public async Task Download_when_down_throws()
        {
            var repository = azurite.CreateUnreachableRepository(SiteSettings);

            AzuriteFixture.AssertStorageFailure(await Record.ExceptionAsync(() => repository.DownloadAsync("a.bin", cancellationToken: Ct)));
        }

        [Fact]
        public async Task Operation_timeout_raises_TimeoutException()
        {
            var repository = azurite.CreateUnreachableRepository(o =>
            {
                o.MaxRetries = 10;
                o.RetryDelay = TimeSpan.FromSeconds(1);
                o.RetryMode = RetryMode.Fixed;
                o.OperationTimeout = TimeSpan.FromSeconds(2);
            });
            var watch = Stopwatch.StartNew();

            await Assert.ThrowsAsync<TimeoutException>(() => repository.DownloadAsync("a.bin", cancellationToken: Ct));

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
        }

        [Fact]
        public async Task Caller_cancellation_raises_OperationCanceledException()
        {
            var repository = azurite.CreateUnreachableRepository(o =>
            {
                o.MaxRetries = 10;
                o.RetryDelay = TimeSpan.FromSeconds(1);
                o.RetryMode = RetryMode.Fixed;
            });
            using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500)))
            {
                var error = await Record.ExceptionAsync(() => repository.DownloadAsync("a.bin", cancellationToken: cancellation.Token));

                Assert.IsAssignableFrom<OperationCanceledException>(error);
            }
        }

        [Fact]
        public void Defaults_leave_sdk_retry_policy()
        {
            var expected = new BlobClientOptions().Retry;

            var actual = AzureBlobClientFactory.CreateClientOptions(new AzureStorageOptions()).Retry;

            Assert.Equal(expected.MaxRetries, actual.MaxRetries);
            Assert.Equal(expected.Delay, actual.Delay);
            Assert.Equal(expected.Mode, actual.Mode);
        }
    }
}
