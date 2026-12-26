using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading.Caching
{
    public class CacheFactoryException(string? message, Exception? innerException) : Exception(message, innerException)
    {
    }

    public enum CacheEvictionPolicy
    {
        /// <summary>Evicts the entry with the oldest last access (read or write).</summary>
        LeastRecentlyUsed,

        /// <summary>Evicts the entry that entered the cache first; <see cref="MemoryCache{TKey, TValue}.TryUpdate"/> does not change it.</summary>
        OldestCreated
    }

    /// <param name="Capacity">Maximum number of entries; 0 means unlimited.</param>
    /// <param name="TimeToLive">Entry lifetime; null means 5 minutes, <see cref="Timeout.InfiniteTimeSpan"/> means no expiration.</param>
    /// <param name="EvictionInterval">Period of the background sweep of expired entries; null means 10% of the time to live (at least 300 ms, at most about 49.7 days). It must be between 1 ms and about 49.7 days.</param>
    /// <param name="ThrowIfCapacityExceeded">When the cache is full, throw <see cref="InvalidOperationException"/> instead of evicting. Ignored when <paramref name="Capacity"/> is 0.</param>
    /// <param name="SlidingExpiration">Each read pushes the expiration forward.</param>
    /// <param name="EvictionPolicy">Which entry is evicted when the cache is full.</param>
    /// <param name="TimeProvider">Its monotonic clock (<see cref="System.TimeProvider.GetTimestamp"/>) drives expiration and eviction order, so wall clock changes have no effect; its timer drives the sweep. <see cref="System.TimeProvider.System"/> when null.</param>
    public record MemoryCacheOptions
    (
        int Capacity = 0,
        TimeSpan? TimeToLive = null,
        TimeSpan? EvictionInterval = null,
        bool ThrowIfCapacityExceeded = false,
        bool SlidingExpiration = false,
        CacheEvictionPolicy EvictionPolicy = CacheEvictionPolicy.LeastRecentlyUsed,
        TimeProvider? TimeProvider = null
    );

    /// <summary>
    /// In-memory cache whose main feature is <see cref="GetOrCreateAsync"/>: the value is created on the fly
    /// when the key is missing, running the factory once per key even under concurrent calls.
    /// The factory runs on the thread pool, not on the caller's <see cref="SynchronizationContext"/>.
    /// </summary>
    public sealed class MemoryCache<TKey, TValue> : IDisposable
        where TKey : notnull
    {
        // Thrown by a flight when the factory fails, so that every waiter can wrap it in its own CacheFactoryException.
        private sealed class FactoryFailedException(Exception innerException) : Exception(null, innerException);

        private sealed class Entry(TValue value, long created, long lastWritten, long lastAccess)
        {
            public TValue Value { get; } = value;
            public long Created { get; } = created;
            public long LastWritten { get; } = lastWritten;
            public long LastAccess => Interlocked.Read(ref lastAccess);

            public void Touch(long now) => Interlocked.Exchange(ref lastAccess, now);

            public Entry WithValue(TValue value, long now) => new(value, Created, now, now);
        }

        // The range of periods PeriodicTimer accepts.
        private static readonly TimeSpan MinTimerPeriod = TimeSpan.FromMilliseconds(1);
        private static readonly TimeSpan MaxTimerPeriod = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

        private readonly ConcurrentDictionary<TKey, Entry> _entries = [];
        private readonly ConcurrentDictionary<TKey, AsyncLazy<TValue>> _inFlight = [];
        // Makes capacity checks and insertions atomic, and the promotion of a flight atomic with TryRemove and Clear.
        private readonly Lock _writeLock = new();
        private readonly CancellationTokenSource _cancellationTokenSource = new();
        private readonly CancellationToken _cancellationToken;
        private readonly TimeProvider _timeProvider;
        private readonly PeriodicTimer? _sweepTimer;
        private int _disposed;

        public readonly int Capacity;
        public readonly TimeSpan TimeToLive;
        public readonly TimeSpan EvictionInterval;
        public readonly bool ThrowIfCapacityExceeded;
        public readonly bool SlidingExpiration;
        public readonly CacheEvictionPolicy EvictionPolicy;

        /// <summary>
        /// Number of entries in the cache. It includes expired entries the background sweep has not removed yet,
        /// so it can be late by at most one <see cref="EvictionInterval"/>. Running factories are not counted.
        /// </summary>
        public int Count
        {
            get
            {
                ThrowIfDisposed();
                return _entries.Count;
            }
        }

        /// <summary>Keys of the live entries (expired entries are skipped). O(n).</summary>
        public TKey[] Keys
        {
            get
            {
                ThrowIfDisposed();
                long now = Now();
                var keys = _entries
                    .Where(x => !IsExpired(x.Value, now))
                    .Select(x => x.Key);

                return keys.ToArray();
            }
        }

        /// <summary>Values of the live entries (expired entries are skipped). O(n).</summary>
        public TValue[] Values
        {
            get
            {
                ThrowIfDisposed();
                long now = Now();
                var values = _entries
                    .Where(x => !IsExpired(x.Value, now))
                    .Select(x => x.Value.Value);

                return values.ToArray();
            }
        }

        public MemoryCache() : this(new MemoryCacheOptions())
        {
        }

        public MemoryCache(MemoryCacheOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            TimeSpan timeToLive = options.TimeToLive ?? TimeSpan.FromMinutes(5);

            if (options.Capacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), options.Capacity, "Capacity cannot be negative");
            }

            if (timeToLive != Timeout.InfiniteTimeSpan && timeToLive <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(options), timeToLive, "TimeToLive must be positive or Timeout.InfiniteTimeSpan");
            }

            if (options.EvictionInterval is TimeSpan evictionInterval && (evictionInterval < MinTimerPeriod || evictionInterval > MaxTimerPeriod))
            {
                throw new ArgumentOutOfRangeException(nameof(options), evictionInterval, $"EvictionInterval must be between {MinTimerPeriod} and {MaxTimerPeriod}");
            }

            Capacity = options.Capacity;
            TimeToLive = timeToLive;
            EvictionInterval = options.EvictionInterval
                ?? TimeSpan.FromTicks(Math.Clamp(timeToLive.Ticks / 10, TimeSpan.FromMilliseconds(300).Ticks, MaxTimerPeriod.Ticks)); // 10%
            ThrowIfCapacityExceeded = options.ThrowIfCapacityExceeded;
            SlidingExpiration = options.SlidingExpiration;
            EvictionPolicy = options.EvictionPolicy;

            _timeProvider = options.TimeProvider ?? TimeProvider.System;
            _cancellationToken = _cancellationTokenSource.Token;

            // Every field is assigned before the sweep starts.
            if (timeToLive != Timeout.InfiniteTimeSpan)
            {
                _sweepTimer = new PeriodicTimer(EvictionInterval, _timeProvider);
                _ = SweepAsync(_sweepTimer);
            }
        }

        public async ValueTask<TValue> GetOrCreateAsync(TKey key, Func<CancellationToken, ValueTask<TValue>> valueFactory, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(valueFactory);
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            if (TryGetValue(key, out TValue? cachedValue))
            {
                return cachedValue!;
            }

            if (!_inFlight.TryGetValue(key, out AsyncLazy<TValue>? flight))
            {
                AsyncLazy<TValue> candidate = null!;
                candidate = new AsyncLazy<TValue>(() => RunFlightAsync(key, valueFactory, candidate));
                flight = _inFlight.GetOrAdd(key, candidate);
            }

            try
            {
                return await flight.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (FactoryFailedException ex)
            {
                throw new CacheFactoryException("An error occurred in creating the value", ex.InnerException);
            }
        }

        public bool TryGetValue(TKey key, out TValue? value)
        {
            ThrowIfDisposed();

            value = default;
            if (!_entries.TryGetValue(key, out Entry? entry))
            {
                return false;
            }

            long now = Now();
            if (IsExpired(entry, now))
            {
                _entries.TryRemove(new KeyValuePair<TKey, Entry>(key, entry));
                return false;
            }

            entry.Touch(now);
            value = entry.Value;
            return true;
        }

        /// <summary>
        /// Removes the key. When a factory is running for the key it is detached: its waiters still get the value,
        /// which is not cached, and returns <c>false</c> because there is no value yet.
        /// </summary>
        public bool TryRemove(TKey key, out TValue? value)
        {
            ThrowIfDisposed();

            value = default;
            Entry? entry;
            lock (_writeLock)
            {
                _inFlight.TryRemove(key, out _);

                if (!_entries.TryRemove(key, out entry))
                {
                    return false;
                }
            }

            if (IsExpired(entry, Now()))
            {
                return false;
            }

            value = entry.Value;
            return true;
        }

        /// <summary>Removes every entry and detaches every running factory: its waiters still get the value, which is not cached.</summary>
        public void Clear()
        {
            ThrowIfDisposed();

            lock (_writeLock)
            {
                _inFlight.Clear();
                _entries.Clear();
            }
        }

        /// <summary>Adds the value if the key is missing and has no running factory.</summary>
        /// <exception cref="InvalidOperationException">The cache is full and <see cref="ThrowIfCapacityExceeded"/> is set.</exception>
        public bool TryAdd(TKey key, TValue value)
        {
            ThrowIfDisposed();

            if (_inFlight.ContainsKey(key))
            {
                return false;
            }

            long now = Now();
            return TryInsert(key, new Entry(value, now, now, now));
        }

        public bool TryUpdate(TKey key, TValue value)
        {
            ThrowIfDisposed();

            while (_entries.TryGetValue(key, out Entry? entry))
            {
                long now = Now();
                if (IsExpired(entry, now))
                {
                    _entries.TryRemove(new KeyValuePair<TKey, Entry>(key, entry));
                    return false;
                }

                if (_entries.TryUpdate(key, entry.WithValue(value, now), entry))
                {
                    return true;
                }
            }

            return false;
        }

        public bool ContainsKey(TKey key)
        {
            ThrowIfDisposed();

            return _entries.TryGetValue(key, out Entry? entry) && !IsExpired(entry, Now());
        }

        /// <summary>Cancels the token of the running factories and releases every entry, without waiting for them.</summary>
        /// <exception cref="AggregateException">A callback registered on that token threw; the cache has been released anyway.</exception>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                _cancellationTokenSource.Cancel();
            }
            finally
            {
                _sweepTimer?.Dispose();
                _inFlight.Clear();
                _entries.Clear();
                _cancellationTokenSource.Dispose();
            }
        }

        private async Task<TValue> RunFlightAsync(TKey key, Func<CancellationToken, ValueTask<TValue>> valueFactory, AsyncLazy<TValue> self)
        {
            try
            {
                // Another flight may have finished after the caller's lookups. It cached its value before leaving
                // _inFlight, and this one could enter only afterwards, so a lookup made here cannot miss it.
                if (TryGetValue(key, out TValue? cachedValue))
                {
                    return cachedValue!;
                }

                ThrowIfFull();

                // The factory starts behind a yield: the caller that creates the flight never runs its synchronous part,
                // and a synchronous throw lands in the task. Unlike Task.Yield, this yield does not return to the caller's
                // SynchronizationContext, whose thread may be the one waiting for the value.
                await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

                TValue value;
                try
                {
                    value = await valueFactory(_cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new FactoryFailedException(ex);
                }

                Promote(key, value, self);
                return value;
            }
            finally
            {
                // After the promotion, so a caller arriving in between finds the value in one of the two dictionaries.
                _inFlight.TryRemove(new KeyValuePair<TKey, AsyncLazy<TValue>>(key, self));
            }
        }

        private void Promote(TKey key, TValue value, AsyncLazy<TValue> flight)
        {
            lock (_writeLock)
            {
                long now = Now();

                // A detached flight (TryRemove, Clear, Dispose) never caches its value.
                if (!_inFlight.TryGetValue(key, out AsyncLazy<TValue>? current) || !ReferenceEquals(current, flight))
                {
                    return;
                }

                TryInsert(key, new Entry(value, now, now, now));
            }
        }

        // Adds the entry unless the key already has a live one. Capacity is enforced here, under the write lock.
        private bool TryInsert(TKey key, Entry entry)
        {
            if (Capacity <= 0)
            {
                return TryInsertCore(key, entry);
            }

            lock (_writeLock)
            {
                return TryInsertCore(key, entry);
            }
        }

        private bool TryInsertCore(TKey key, Entry entry)
        {
            long now = Now();

            if (_entries.TryGetValue(key, out Entry? existing))
            {
                if (!IsExpired(existing, now))
                {
                    return false;
                }

                _entries.TryRemove(new KeyValuePair<TKey, Entry>(key, existing));
            }

            if (Capacity > 0 && _entries.Count >= Capacity)
            {
                RemoveExpired(now);

                if (_entries.Count >= Capacity)
                {
                    if (ThrowIfCapacityExceeded)
                    {
                        throw new InvalidOperationException("The capacity has been exceeded");
                    }

                    EvictVictim();
                }
            }

            bool added = _entries.TryAdd(key, entry);

            if (added && Volatile.Read(ref _disposed) != 0)
            {
                _entries.Clear();
            }

            return added;
        }

        private void EvictVictim()
        {
            while (true)
            {
                KeyValuePair<TKey, Entry>? victim = null;
                long victimTimestamp = long.MaxValue;

                foreach (KeyValuePair<TKey, Entry> pair in _entries)
                {
                    long timestamp = EvictionPolicy == CacheEvictionPolicy.OldestCreated
                        ? pair.Value.Created
                        : pair.Value.LastAccess;

                    if (victim is null || timestamp < victimTimestamp)
                    {
                        victim = pair;
                        victimTimestamp = timestamp;
                    }
                }

                if (victim is null || _entries.TryRemove(victim.Value))
                {
                    return;
                }
            }
        }

        // Before the factory starts: with ThrowIfCapacityExceeded a full cache fails fast.
        private void ThrowIfFull()
        {
            if (Capacity <= 0 || !ThrowIfCapacityExceeded || _entries.Count < Capacity)
            {
                return;
            }

            lock (_writeLock)
            {
                if (_entries.Count >= Capacity)
                {
                    RemoveExpired(Now());
                }

                if (_entries.Count >= Capacity)
                {
                    throw new InvalidOperationException("The capacity has been exceeded");
                }
            }
        }

        private async Task SweepAsync(PeriodicTimer timer)
        {
            try
            {
                while (await timer.WaitForNextTickAsync(_cancellationToken).ConfigureAwait(false))
                {
                    RemoveExpired(Now());
                }
            }
            catch (OperationCanceledException)
            {
                // The cache has been disposed.
            }
        }

        private void RemoveExpired(long now)
        {
            if (TimeToLive == Timeout.InfiniteTimeSpan)
            {
                return;
            }

            foreach (KeyValuePair<TKey, Entry> pair in _entries)
            {
                if (IsExpired(pair.Value, now))
                {
                    _entries.TryRemove(pair);
                }
            }
        }

        private bool IsExpired(Entry entry, long now)
        {
            if (TimeToLive == Timeout.InfiniteTimeSpan)
            {
                return false;
            }

            long reference = SlidingExpiration ? entry.LastAccess : entry.LastWritten;
            return _timeProvider.GetElapsedTime(reference, now) > TimeToLive;
        }

        private long Now() => _timeProvider.GetTimestamp();

        private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }
}
