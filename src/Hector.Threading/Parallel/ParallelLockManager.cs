using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading.Parallel
{
    public class ParallelLockManager<TKey> : IDisposable
        where TKey : notnull
    {
        private readonly int _maxConcurrencyPerKey;
        private readonly Dictionary<TKey, KeyLock> _keyLocks = new();
        private readonly object _keyLocksGate = new();
        private volatile bool _disposed;

        public ParallelLockManager(int maxConcurrencyPerKey = 1)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrencyPerKey, 1);
            _maxConcurrencyPerKey = maxConcurrencyPerKey;
        }

        internal int TrackedKeyCount
        {
            get
            {
                lock (_keyLocksGate)
                {
                    return _keyLocks.Count;
                }
            }
        }

        // timeoutSeconds has no infinite value: pass a null TimeSpan to the other overload. Zero tries once without waiting.
        public Task<T> ExecuteLockedCallAsync<T>(TKey key, Func<Task<T>> action, int timeoutSeconds, CancellationToken ctoken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(timeoutSeconds);

            return ExecuteLockedCallAsync(key, action, timeoutSeconds.Seconds(), ctoken);
        }

        // A null timeout or Timeout.InfiniteTimeSpan waits forever; TimeSpan.Zero tries once without waiting.
        public Task<T> ExecuteLockedCallAsync<T>(TKey key, Func<Task<T>> action, TimeSpan? timeout = null, CancellationToken ctoken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            TimeSpan wait = timeout ?? Timeout.InfiniteTimeSpan;
            if (wait < TimeSpan.Zero && wait != Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The timeout must not be negative, except Timeout.InfiniteTimeSpan.");
            }

            return ExecuteLockedCallCoreAsync(key, action, wait, ctoken);
        }

        private async Task<T> ExecuteLockedCallCoreAsync<T>(TKey key, Func<Task<T>> action, TimeSpan timeout, CancellationToken ctoken)
        {
            KeyLock keyLock = Enter(key);

            try
            {
                if (!await keyLock.Semaphore.WaitAsync(timeout, ctoken).ConfigureAwait(false))
                {
                    throw new TimeoutException($"The lock for key '{key}' was not acquired within the timeout.");
                }
            }
            catch
            {
                Leave(key, keyLock);
                throw;
            }

            try
            {
                return await action().ConfigureAwait(false);
            }
            finally
            {
                keyLock.Semaphore.Release();
                Leave(key, keyLock);
            }
        }

        // Rejects new calls; calls already holding or waiting complete normally, and each semaphore is
        // disposed by its last user.
        public void Dispose()
        {
            _disposed = true;
        }

        // The entry is tracked from the moment a call starts waiting on the key until the last call ends.
        // Get-or-create plus increment, and decrement plus removal, run under one lock: with a lock-free
        // dictionary alone, an acquire racing a removal would hand out a semaphore no longer in the
        // dictionary, and two calls on the same key would enter together.
        private KeyLock Enter(TKey key)
        {
            lock (_keyLocksGate)
            {
                if (!_keyLocks.TryGetValue(key, out KeyLock? keyLock))
                {
                    keyLock = new KeyLock(new SemaphoreSlim(_maxConcurrencyPerKey, _maxConcurrencyPerKey));
                    _keyLocks.Add(key, keyLock);
                }

                keyLock.Users++;
                return keyLock;
            }
        }

        private void Leave(TKey key, KeyLock keyLock)
        {
            lock (_keyLocksGate)
            {
                keyLock.Users--;
                if (keyLock.Users == 0)
                {
                    _keyLocks.Remove(key);
                    keyLock.Semaphore.Dispose();
                }
            }
        }

        private sealed class KeyLock(SemaphoreSlim semaphore)
        {
            public SemaphoreSlim Semaphore { get; } = semaphore;

            public int Users { get; set; }
        }
    }
}
