using System;
using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace FileStorage.Tests.Helpers
{
    /// <summary>
    /// A context whose posted callbacks never run while its thread is blocked,
    /// like an ASP.NET request on .NET Framework. Library code that captures it deadlocks.
    /// </summary>
    public sealed class SingleThreadSynchronizationContext : SynchronizationContext
    {
        readonly BlockingCollection<Tuple<SendOrPostCallback, object>> queue = new BlockingCollection<Tuple<SendOrPostCallback, object>>();

        public override void Post(SendOrPostCallback d, object state) => queue.Add(Tuple.Create(d, state));

        public override void Send(SendOrPostCallback d, object state) => throw new NotSupportedException();

        /// <summary>Returns false if <paramref name="action"/>, blocked on from the context thread, does not finish in time.</summary>
        public static bool Run(Func<Task> action, TimeSpan timeout)
        {
            var finished = new ManualResetEventSlim();
            Exception error = null;

            var thread = new Thread(() =>
            {
                SetSynchronizationContext(new SingleThreadSynchronizationContext());
                try
                {
                    action().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finished.Set();
            })
            { IsBackground = true };

            thread.Start();

            var completed = finished.Wait(timeout);
            if (completed && error != null)
                ExceptionDispatchInfo.Capture(error).Throw();

            return completed;
        }
    }
}
