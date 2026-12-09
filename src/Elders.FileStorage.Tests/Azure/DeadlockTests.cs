using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FileStorage.Tests.Helpers;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Azure
{
    [Collection(AzuriteCollection.Name)]
    public class DeadlockTests
    {
        static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
        readonly AzuriteFixture azurite;

        public DeadlockTests(AzuriteFixture azurite) => this.azurite = azurite;

        [Fact]
        public void Helper_detects_code_that_captures_the_context()
        {
            Assert.False(SingleThreadSynchronizationContext.Run(async () => await Task.Delay(10), TimeSpan.FromSeconds(2)));
        }

        [Fact]
        public async Task Blocking_upload_does_not_deadlock()
        {
            var repository = await azurite.CreateRepositoryAsync();

            Assert.True(SingleThreadSynchronizationContext.Run(() => repository.UploadAsync("a.bin", new byte[] { 1 }, new List<FileMeta>()), Timeout));
        }

        [Fact]
        public async Task Blocking_download_does_not_deadlock()
        {
            var repository = await azurite.CreateRepositoryAsync();
            await repository.UploadAsync("a.bin", new byte[] { 1 }, new List<FileMeta>(), cancellationToken: Ct);

            Assert.True(SingleThreadSynchronizationContext.Run(() => repository.DownloadAsync("a.bin"), Timeout));
        }

        [Fact]
        public async Task Blocking_delete_does_not_deadlock()
        {
            var repository = await azurite.CreateRepositoryAsync();
            await repository.UploadAsync("a.bin", new byte[] { 1 }, new List<FileMeta>(), cancellationToken: Ct);

            Assert.True(SingleThreadSynchronizationContext.Run(() => repository.DeleteAsync("a.bin"), Timeout));
        }

        [Fact]
        public async Task Blocking_upload_with_operation_timeout_does_not_deadlock()
        {
            var repository = await azurite.CreateRepositoryAsync(o => o.OperationTimeout = TimeSpan.FromSeconds(20));

            Assert.True(SingleThreadSynchronizationContext.Run(() => repository.UploadAsync("a.bin", new byte[] { 1 }, new List<FileMeta>()), Timeout));
        }
    }
}
