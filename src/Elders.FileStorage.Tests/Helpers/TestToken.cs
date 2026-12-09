using System.Threading;
using Xunit;

namespace FileStorage.Tests.Helpers
{
    public static class TestToken
    {
        public static CancellationToken Ct => TestContext.Current.CancellationToken;
    }
}
