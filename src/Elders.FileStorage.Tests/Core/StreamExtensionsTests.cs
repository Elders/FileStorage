using System;
using System.IO;
using System.Threading.Tasks;
using FileStorage.Extensions;
using Xunit;
using static FileStorage.Tests.Helpers.TestToken;

namespace FileStorage.Tests.Core
{
    public class StreamExtensionsTests
    {
        static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            new Random(42).NextBytes(bytes);
            return bytes;
        }

        [Fact]
        public void ToByteArray_reads_whole_stream()
        {
            var bytes = RandomBytes(100_000);

            Assert.Equal(bytes, new MemoryStream(bytes).ToByteArray());
        }

        [Fact]
        public async Task ToByteArrayAsync_reads_whole_stream()
        {
            var bytes = RandomBytes(100_000);

            Assert.Equal(bytes, await new MemoryStream(bytes).ToByteArrayAsync(cancellationToken: Ct));
        }
    }
}
