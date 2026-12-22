using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading.Collections
{
    public sealed class AsyncRefillEnumerator<T>(Func<int, Task<T[]>> factory, int windowSize)
    {
        private readonly Func<int, Task<T[]>> _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        private readonly int _windowSize = windowSize > 0 ? windowSize : throw new ArgumentOutOfRangeException(nameof(windowSize));
        private readonly ConcurrentQueue<T> _queue = new();
        private readonly SemaphoreSlim _refillGate = new(1, 1);

        /// <summary>Returns the next buffered item, asking the factory for a new window when none is left.</summary>
        /// <param name="cancellationToken">
        /// Cancels this call while it waits for a refill run by another caller. A refill started by this call is not cancelled.
        /// </param>
        /// <returns>The next item. The <see cref="ValueTask{TResult}"/> must be awaited only once.</returns>
        /// <exception cref="InvalidOperationException">The factory returned no items.</exception>
        public async ValueTask<T> GetNextValueAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_queue.TryDequeue(out T? value))
            {
                return value;
            }

            await _refillGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Another caller may have refilled while this one was waiting
                if (_queue.TryDequeue(out value))
                {
                    return value;
                }

                T[] items = await _factory(_windowSize).ConfigureAwait(false);
                if (items.Length == 0)
                {
                    throw new InvalidOperationException("Unable to generate more values");
                }

                // The first item is kept for this caller, so that no other one can take it
                foreach (T item in items.Skip(1))
                {
                    _queue.Enqueue(item);
                }

                return items[0];
            }
            finally
            {
                _refillGate.Release();
            }
        }
    }
}
