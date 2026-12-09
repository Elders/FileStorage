using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FileStorage.Extensions
{
    public static class StreamExtentions
    {
        const int BufferSize = 16 * 1024;

        public static byte[] ToByteArray(this Stream input)
        {
            using (var ms = new MemoryStream())
            {
                input.CopyTo(ms, BufferSize);
                return ms.ToArray();
            }
        }

        public static async Task<byte[]> ToByteArrayAsync(this Stream input, CancellationToken cancellationToken = default)
        {
            using (var ms = new MemoryStream())
            {
                await input.CopyToAsync(ms, BufferSize, cancellationToken).ConfigureAwait(false);
                return ms.ToArray();
            }
        }
    }
}
