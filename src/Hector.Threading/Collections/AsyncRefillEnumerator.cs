using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading.Collections
{
    public sealed class AsyncRefillEnumerator<T>(Func<int, Task<T[]>> factory, int windowSize)
    {
        private AsyncLazy<ConcurrentQueue<T>>? _lazyQueue;

        /// <summary>Returns the next buffered item, asking the factory for a new window when none is left.</summary>
        /// <param name="cancellationToken">
        /// Cancels this call, including its wait on a running refill. The refill itself keeps running for the other callers.
        /// </param>
        /// <returns>The next item. The <see cref="ValueTask{TResult}"/> must be awaited only once.</returns>
        public ValueTask<T> GetNextValueAsync(CancellationToken cancellationToken = default) =>
            InternalGetNextValueAsync(cancellationToken);

        private async ValueTask<T> InternalGetNextValueAsync(CancellationToken cancellationToken, int depth = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AsyncLazy<ConcurrentQueue<T>> lazyQueue =
                Interlocked.CompareExchange(ref _lazyQueue, new AsyncLazy<ConcurrentQueue<T>>(CreateQueueAsync), null)
                ?? _lazyQueue;

            ConcurrentQueue<T> queue = await lazyQueue.Value.WaitAsync(cancellationToken).ConfigureAwait(false);

            if (queue.TryDequeue(out T? value))
            {
                return value;
            }
            else if (depth > 1)
            {
                throw new InvalidOperationException("Unable to generate more values");
            }

            Interlocked.CompareExchange(ref _lazyQueue, null, lazyQueue);
            return await InternalGetNextValueAsync(cancellationToken, ++depth).ConfigureAwait(false);
        }

        private async Task<ConcurrentQueue<T>> CreateQueueAsync()
        {
            T[] items = await factory(windowSize).ConfigureAwait(false);
            return new ConcurrentQueue<T>(items);
        }
    }
}
