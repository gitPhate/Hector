using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Threading.Caching;
using Microsoft.Extensions.Time.Testing;

namespace Hector.Threading.Tests.Caching
{
    public class MemoryCacheTests
    {
        private static readonly TimeSpan TimeToLive = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(10);

        // The clock never reaches the interval in tests that do not exercise the sweep.
        private static readonly TimeSpan NoSweep = TimeSpan.FromDays(1);

        private static MemoryCache<string, int> NewCache(
            TimeProvider clock,
            int capacity = 0,
            bool throwIfCapacityExceeded = false,
            CacheEvictionPolicy policy = CacheEvictionPolicy.LeastRecentlyUsed,
            bool slidingExpiration = false,
            TimeSpan? timeToLive = null,
            TimeSpan? evictionInterval = null) =>
            new(new MemoryCacheOptions(
                Capacity: capacity,
                TimeToLive: timeToLive ?? TimeToLive,
                EvictionInterval: evictionInterval ?? NoSweep,
                ThrowIfCapacityExceeded: throwIfCapacityExceeded,
                SlidingExpiration: slidingExpiration,
                EvictionPolicy: policy,
                TimeProvider: clock));

        private static ValueTask<int> Immediate(int value) => new(value);

        // A clock that records whether the timers it created have been disposed.
        private sealed class TimerTrackingClock : TimeProvider
        {
            public bool TimerDisposed { get; private set; }

            public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
                new TrackedTimer(base.CreateTimer(callback, state, dueTime, period), this);

            private sealed class TrackedTimer(ITimer timer, TimerTrackingClock clock) : ITimer
            {
                public bool Change(TimeSpan dueTime, TimeSpan period) => timer.Change(dueTime, period);

                public void Dispose()
                {
                    clock.TimerDisposed = true;
                    timer.Dispose();
                }

                public ValueTask DisposeAsync()
                {
                    clock.TimerDisposed = true;
                    return timer.DisposeAsync();
                }
            }
        }

        // Not inlined, so that only the cache keeps the value alive.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference AddTrackedValue(MemoryCache<string, object> cache)
        {
            object value = new();
            cache.TryAdd("k", value);
            return new WeakReference(value);
        }

        // Not inlined, so that only the cache keeps the running factory, and what it holds, alive.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference StartTrackedFactory(MemoryCache<string, object> cache, TaskCompletionSource started)
        {
            object state = new();
            TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
            async ValueTask<object> Create(CancellationToken token)
            {
                token.Register(() => throw new InvalidOperationException("boom"));
                started.SetResult();
                await never.Task;
                return state;
            }

            _ = cache.GetOrCreateAsync("running", Create);
            return new WeakReference(state);
        }

        // A clock whose wall time can be corrected without any time elapsing.
        private sealed class CorrectableClock : TimeProvider
        {
            private readonly FakeTimeProvider _elapsed = new();

            public TimeSpan Correction { get; set; }

            public override long TimestampFrequency => _elapsed.TimestampFrequency;

            public void Advance(TimeSpan delta) => _elapsed.Advance(delta);

            public override long GetTimestamp() => _elapsed.GetTimestamp();

            public override DateTimeOffset GetUtcNow() => _elapsed.GetUtcNow() + Correction;
        }

        // A context whose thread is busy: posted callbacks never run.
        private sealed class StalledSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object? state)
            {
            }
        }

        private static async Task<Exception?> CatchAsync(Task task)
        {
            try
            {
                await task;
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        // The sweep runs on the thread pool after the clock advances: wait for its outcome without sleeping.
        // The timeout only guards against a hang when the sweep never removes the entry.
        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            using CancellationTokenSource guard = new(TimeSpan.FromSeconds(30));

            while (!condition())
            {
                guard.Token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }

        // A factory that signals when it starts and runs until the test releases it.
        private sealed class ControlledFactory(int value)
        {
            private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _calls;

            public int Calls => Volatile.Read(ref _calls);
            public Task Started => _started.Task;

            public void Release() => _release.TrySetResult();

            public async ValueTask<int> CreateAsync(CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _calls);
                _started.TrySetResult();
                await _release.Task.ConfigureAwait(false);
                return value;
            }

            public async ValueTask<int> CreateHonouringTokenAsync(CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _calls);
                _started.TrySetResult();
                await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return value;
            }
        }

        // Runs an action on another thread at the n-th call the cache makes into the clock or the key once armed,
        // and resumes the caller when the action has finished or is blocked by the cache.
        private sealed class Interleaving
        {
            private Action? _action;
            private int _remaining;
            private Thread? _thread;

            public bool Ran => _thread is not null;

            public void Arm(int step, Action action)
            {
                _remaining = step;
                _action = action;
            }

            public void Step()
            {
                if (_action is null || --_remaining > 0)
                {
                    return;
                }

                Action action = _action;
                _action = null;
                _thread = new Thread(() => action());
                _thread.Start();
                SpinWait.SpinUntil(() => (_thread.ThreadState & (ThreadState.Stopped | ThreadState.WaitSleepJoin)) != 0);
            }

            public void Join() => _thread?.Join();
        }

        private sealed class InterleavingClock(Interleaving interleaving) : TimeProvider
        {
            public override long GetTimestamp()
            {
                interleaving.Step();
                return 0;
            }
        }

        private sealed class InterleavingKey(Interleaving interleaving)
        {
            public override int GetHashCode()
            {
                interleaving.Step();
                return 1;
            }

            public override bool Equals(object? obj) => ReferenceEquals(this, obj);
        }

        private static async Task<bool> IsCachedAfterInvalidationDuringCreationAsync(int step, Action<MemoryCache<InterleavingKey, int>, InterleavingKey> invalidate)
        {
            Interleaving interleaving = new();
            InterleavingKey key = new(interleaving);
            using MemoryCache<InterleavingKey, int> cache = new(new MemoryCacheOptions(
                TimeToLive: TimeToLive,
                EvictionInterval: NoSweep,
                TimeProvider: new InterleavingClock(interleaving)));
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync(key, factory.CreateAsync).AsTask();
            await factory.Started;

            interleaving.Arm(step, () => invalidate(cache, key));
            factory.Release();
            await waiter;
            interleaving.Join();

            interleaving.Ran.Should().BeTrue();
            return cache.ContainsKey(key);
        }

        #region GetOrCreateAsync

        [Fact]
        public async Task GetOrCreateAsync_MissingKey_CreatesAndCachesValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            int value = await cache.GetOrCreateAsync("k", _ => Immediate(42));

            value.Should().Be(42);
            cache.TryGetValue("k", out int cached).Should().BeTrue();
            cached.Should().Be(42);
        }

        [Fact]
        public async Task GetOrCreateAsync_LiveKey_ReturnsCachedValueWithoutInvokingFactory()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("k", 1);
            int calls = 0;

            int value = await cache.GetOrCreateAsync("k", _ => { calls++; return Immediate(2); });

            value.Should().Be(1);
            calls.Should().Be(0);
        }

        [Fact]
        public async Task GetOrCreateAsync_ConcurrentCallsOnSameKey_InvokesFactoryOnceAndSharesValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(7);

            // Every call has joined the flight when the array is built: the factory has not been released yet.
            Task<int>[] callers = Enumerable.Range(0, 10)
                .Select(_ => cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask())
                .ToArray();
            await factory.Started;
            factory.Release();
            int[] values = await Task.WhenAll(callers);

            values.Should().OnlyContain(x => x == 7).And.HaveCount(10);
            factory.Calls.Should().Be(1);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public async Task GetOrCreateAsync_SecondCallArrivingDuringTheFirst_InvokesFactoryOnceAndSharesValue(int step)
        {
            Interleaving interleaving = new();
            InterleavingKey key = new(interleaving);
            using MemoryCache<InterleavingKey, int> cache = new(new MemoryCacheOptions(
                TimeToLive: TimeToLive,
                EvictionInterval: NoSweep,
                TimeProvider: new InterleavingClock(interleaving)));
            int calls = 0;
            ValueTask<int> Create(CancellationToken _) => Immediate(Interlocked.Increment(ref calls));
            Task<int>? second = null;

            // The second call spins so that its thread only counts as blocked when the cache blocks it.
            interleaving.Arm(step, () =>
            {
                second = cache.GetOrCreateAsync(key, Create).AsTask();
                while (!second.IsCompleted)
                {
                    Thread.Yield();
                }
            });
            int first = await cache.GetOrCreateAsync(key, Create);
            interleaving.Join();

            interleaving.Ran.Should().BeTrue();
            calls.Should().Be(1);
            first.Should().Be(1);
            (await second!).Should().Be(1);
        }

        [Fact]
        public async Task GetOrCreateAsync_ConcurrentCallsOnManyKeysWhileSweepRuns_InvokesFactoryOncePerKeyWithoutErrors()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, timeToLive: TimeSpan.FromHours(1), evictionInterval: SweepInterval);
            ConcurrentDictionary<string, int> calls = new();
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

            ValueTask<int> Create(string key)
            {
                calls.AddOrUpdate(key, 1, (_, n) => n + 1);
                return new ValueTask<int>(release.Task.ContinueWith(_ => int.Parse(key), TaskScheduler.Default));
            }

            string[] keys = Enumerable.Range(0, 20).Select(x => x.ToString()).ToArray();
            Task<int>[] callers = keys
                .SelectMany(key => Enumerable.Range(0, 5).Select(_ => cache.GetOrCreateAsync(key, _ => Create(key)).AsTask()))
                .ToArray();
            for (int i = 0; i < 5; i++)
            {
                clock.Advance(SweepInterval);
                await Task.Yield();
            }

            release.SetResult();
            int[] values = await Task.WhenAll(callers);

            values.Should().Equal(keys.SelectMany(key => Enumerable.Repeat(int.Parse(key), 5)));
            calls.Values.Should().OnlyContain(x => x == 1).And.HaveCount(20);
        }

        [Fact]
        public async Task GetOrCreateAsync_CallerCancelsWhileFactoryRuns_CancelsWithoutWaitingAndOtherCallerStillGetsCachedValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(5);
            using CancellationTokenSource cts = new();
            Task<int> cancelled = cache.GetOrCreateAsync("k", factory.CreateAsync, cts.Token).AsTask();
            Task<int> other = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            cts.Cancel();
            Exception? error = await CatchAsync(cancelled);

            error.Should().BeAssignableTo<OperationCanceledException>();
            other.IsCompleted.Should().BeFalse();
            factory.Release();
            (await other).Should().Be(5);
            cache.TryGetValue("k", out int cached).Should().BeTrue();
            cached.Should().Be(5);
            factory.Calls.Should().Be(1);
        }

        [Fact]
        public async Task GetOrCreateAsync_TokenCancelledBeforeCall_ThrowsAndNeverInvokesFactory()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            int calls = 0;
            using CancellationTokenSource cts = new();
            cts.Cancel();

            Func<Task> act = async () => await cache.GetOrCreateAsync("k", _ => { calls++; return Immediate(1); }, cts.Token);

            await act.Should().ThrowAsync<OperationCanceledException>();
            calls.Should().Be(0);
        }

        [Fact]
        public async Task GetOrCreateAsync_ExpiredKey_InvokesFactoryAgainAndReturnsNewValue()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            int calls = 0;
            ValueTask<int> Create(CancellationToken _) => Immediate(++calls);
            await cache.GetOrCreateAsync("k", Create);

            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));
            int value = await cache.GetOrCreateAsync("k", Create);

            value.Should().Be(2);
            calls.Should().Be(2);
        }

        [Fact]
        public async Task GetOrCreateAsync_FactoryFailsWithConcurrentWaiters_EveryWaiterGetsItsOwnWrapperAroundTheSameException()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            InvalidOperationException failure = new("boom");
            async ValueTask<int> Fail(CancellationToken _)
            {
                await release.Task;
                throw failure;
            }

            Task<int>[] callers = Enumerable.Range(0, 5)
                .Select(_ => cache.GetOrCreateAsync("k", Fail).AsTask())
                .ToArray();
            release.SetResult();
            Exception?[] errors = await Task.WhenAll(callers.Select(CatchAsync));

            errors.Should().AllBeOfType<CacheFactoryException>();
            errors.Distinct().Should().HaveCount(5);
            errors.Select(x => x!.InnerException).Should().OnlyContain(x => ReferenceEquals(x, failure));
        }

        [Fact]
        public async Task GetOrCreateAsync_FactoryFails_DoesNotCacheTheFailureAndNextCallInvokesFactoryAgain()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            int calls = 0;
            ValueTask<int> FailThenSucceed(CancellationToken _) =>
                ++calls == 1 ? throw new InvalidOperationException("boom") : Immediate(9);
            Exception? first = await CatchAsync(cache.GetOrCreateAsync("k", FailThenSucceed).AsTask());

            int value = await cache.GetOrCreateAsync("k", FailThenSucceed);

            first.Should().BeOfType<CacheFactoryException>();
            value.Should().Be(9);
            calls.Should().Be(2);
        }

        [Fact]
        public async Task GetOrCreateAsync_FactoryThrowsSynchronously_WrapsTheExceptionAndNextCallInvokesFactoryAgain()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            int calls = 0;
            InvalidOperationException failure = new("boom");
            Func<CancellationToken, ValueTask<int>> throwing = _ => { calls++; throw failure; };

            Exception? first = await CatchAsync(cache.GetOrCreateAsync("k", throwing).AsTask());
            Exception? second = await CatchAsync(cache.GetOrCreateAsync("k", throwing).AsTask());

            first.Should().BeOfType<CacheFactoryException>().Which.InnerException.Should().BeSameAs(failure);
            second.Should().BeOfType<CacheFactoryException>();
            calls.Should().Be(2);
        }

        [Fact]
        public async Task GetOrCreateAsync_FactoryThrowsOperationCanceled_ThrowsItUnwrapped()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            Func<Task> act = async () => await cache.GetOrCreateAsync("k", _ => throw new OperationCanceledException());

            await act.Should().ThrowAsync<OperationCanceledException>();
        }

        [Fact]
        public async Task GetOrCreateAsync_FactoryBlocksSynchronously_SecondCallOnSameKeyReturnsPendingTaskWithoutBlocking()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            using ManualResetEventSlim unblock = new();
            TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            ValueTask<int> Blocking(CancellationToken _)
            {
                started.SetResult();
                unblock.Wait();
                return Immediate(3);
            }

            ValueTask<int> first = cache.GetOrCreateAsync("k", Blocking);
            await started.Task;
            ValueTask<int> second = cache.GetOrCreateAsync("k", Blocking);

            first.IsCompleted.Should().BeFalse();
            second.IsCompleted.Should().BeFalse();
            unblock.Set();
            (await first).Should().Be(3);
            (await second).Should().Be(3);
        }

        [Fact]
        public async Task GetOrCreateAsync_CallerOnStalledSynchronizationContext_RunsFactoryOutsideItAndCompletes()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            StalledSynchronizationContext context = new();
            SynchronizationContext? factoryContext = context;
            SynchronizationContext? previous = SynchronizationContext.Current;
            Task<int> call;

            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                call = cache.GetOrCreateAsync("k", _ =>
                {
                    factoryContext = SynchronizationContext.Current;
                    return Immediate(1);
                }).AsTask();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }

            // The timeout only guards against a hang when the factory is queued on the stalled context.
            int value = await call.WaitAsync(TimeSpan.FromSeconds(10));

            value.Should().Be(1);
            factoryContext.Should().NotBeSameAs(context);
        }

        [Fact]
        public async Task GetOrCreateAsync_KeyRemovedAndAddedWhileFactoryRuns_WaitersGetFactoryValueAndCacheKeepsAddedValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            cache.TryRemove("k", out _);
            cache.TryAdd("k", 99).Should().BeTrue();
            factory.Release();

            (await waiter).Should().Be(1);
            cache.TryGetValue("k", out int cached).Should().BeTrue();
            cached.Should().Be(99);
        }

        #endregion

        #region TryGetValue

        [Fact]
        public void TryGetValue_MissingKey_ReturnsFalseAndDefault()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            bool found = cache.TryGetValue("k", out int value);

            found.Should().BeFalse();
            value.Should().Be(0);
        }

        [Fact]
        public async Task TryGetValue_ConcurrentReadsAndUpdatesOnLiveKey_EveryReadFindsTheKey()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("k", 0);
            int misses = 0;

            Task[] readers = Enumerable.Range(0, 4)
                .Select(_ => Task.Run(() =>
                {
                    for (int i = 0; i < 2000; i++)
                    {
                        if (!cache.TryGetValue("k", out _))
                        {
                            Interlocked.Increment(ref misses);
                        }
                    }
                }))
                .ToArray();
            Task writer = Task.Run(() =>
            {
                for (int i = 0; i < 2000; i++)
                {
                    cache.TryUpdate("k", i);
                }
            });
            await Task.WhenAll(readers.Append(writer));

            misses.Should().Be(0);
        }

        #endregion

        #region TryAdd

        [Fact]
        public void TryAdd_MissingKey_AddsValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            bool added = cache.TryAdd("k", 1);

            added.Should().BeTrue();
            cache.TryGetValue("k", out int value).Should().BeTrue();
            value.Should().Be(1);
        }

        [Fact]
        public void TryAdd_PresentKey_ReturnsFalseAndKeepsOldValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("k", 1);

            bool added = cache.TryAdd("k", 2);

            added.Should().BeFalse();
            cache.TryGetValue("k", out int value).Should().BeTrue();
            value.Should().Be(1);
        }

        [Fact]
        public async Task TryAdd_KeyWithRunningFactory_ReturnsFalseAndLeavesFactoryAlone()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            bool added = cache.TryAdd("k", 99);
            factory.Release();

            added.Should().BeFalse();
            (await waiter).Should().Be(1);
            cache.TryGetValue("k", out int cached).Should().BeTrue();
            cached.Should().Be(1);
        }

        #endregion

        #region TryRemove

        [Fact]
        public void TryRemove_PresentKey_ReturnsValueAndRemovesKey()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("k", 1);

            bool removed = cache.TryRemove("k", out int value);

            removed.Should().BeTrue();
            value.Should().Be(1);
            cache.ContainsKey("k").Should().BeFalse();
        }

        [Fact]
        public void TryRemove_MissingKey_ReturnsFalse()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            bool removed = cache.TryRemove("k", out int value);

            removed.Should().BeFalse();
            value.Should().Be(0);
        }

        [Fact]
        public async Task TryRemove_KeyWithRunningFactory_ReturnsFalseWaitersGetValueAndCacheStaysEmpty()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            bool removed = cache.TryRemove("k", out _);
            factory.Release();

            removed.Should().BeFalse();
            (await waiter).Should().Be(1);
            cache.Count.Should().Be(0);
            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Fact]
        public async Task GetOrCreateAsync_AfterTryRemoveOnRunningKey_InvokesFactoryAgain()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory detached = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", detached.CreateAsync).AsTask();
            await detached.Started;
            cache.TryRemove("k", out _);
            int calls = 0;

            int value = await cache.GetOrCreateAsync("k", _ => { calls++; return Immediate(2); });
            detached.Release();
            await waiter;

            value.Should().Be(2);
            calls.Should().Be(1);
            cache.TryGetValue("k", out int cached).Should().BeTrue();
            cached.Should().Be(2);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public async Task TryRemove_WhileTheCreatedValueIsBeingCached_ValueDoesNotStayCached(int step)
        {
            bool cached = await IsCachedAfterInvalidationDuringCreationAsync(step, (cache, key) => cache.TryRemove(key, out _));

            cached.Should().BeFalse();
        }

        #endregion

        #region TryUpdate

        [Fact]
        public void TryUpdate_LiveKey_ReplacesValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("k", 1);

            bool updated = cache.TryUpdate("k", 2);

            updated.Should().BeTrue();
            cache.TryGetValue("k", out int value).Should().BeTrue();
            value.Should().Be(2);
        }

        [Fact]
        public void TryUpdate_MissingKey_ReturnsFalseAndAddsNothing()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            bool updated = cache.TryUpdate("k", 2);

            updated.Should().BeFalse();
            cache.Count.Should().Be(0);
        }

        [Fact]
        public void TryUpdate_ExpiredKey_ReturnsFalse()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("k", 1);
            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));

            bool updated = cache.TryUpdate("k", 2);

            updated.Should().BeFalse();
            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Fact]
        public async Task TryUpdate_KeyWithRunningFactory_ReturnsFalse()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            bool updated = cache.TryUpdate("k", 2);
            factory.Release();

            updated.Should().BeFalse();
            (await waiter).Should().Be(1);
        }

        [Fact]
        public void TryUpdate_ValueType_GivesTheNewValueAFullTimeToLiveFromTheUpdate()
        {
            AssertUpdateStartsNewTimeToLive(1, 2);
        }

        [Fact]
        public void TryUpdate_ReferenceType_GivesTheNewValueAFullTimeToLiveFromTheUpdate()
        {
            AssertUpdateStartsNewTimeToLive(new object(), new object());
        }

        private static void AssertUpdateStartsNewTimeToLive<T>(T original, T replacement)
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, T> cache = new(new MemoryCacheOptions(TimeToLive: TimeToLive, EvictionInterval: NoSweep, TimeProvider: clock));
            TimeSpan epsilon = TimeSpan.FromSeconds(1);
            cache.TryAdd("k", original);
            clock.Advance(TimeToLive - epsilon);

            cache.TryUpdate("k", replacement).Should().BeTrue();
            clock.Advance(TimeToLive - epsilon);

            cache.TryGetValue("k", out T? stillLive).Should().BeTrue();
            stillLive.Should().Be(replacement);
            clock.Advance(2 * epsilon);
            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Fact]
        public void TryUpdate_OldestCreatedPolicy_KeepsTheOriginalPlaceForEviction()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: CacheEvictionPolicy.OldestCreated);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryUpdate("A", 10);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            cache.TryAdd("C", 3);

            cache.Keys.Should().BeEquivalentTo(["B", "C"]);
        }

        #endregion

        #region Expiration

        [Fact]
        public void TryGetValue_AbsoluteExpirationAfterTimeToLive_ReturnsFalse()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("k", 1);

            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));

            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Fact]
        public void TryGetValue_AbsoluteExpirationWithReads_ReadsDoNotExtendTheLifetime()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("k", 1);
            clock.Advance(TimeToLive - TimeSpan.FromSeconds(1));
            cache.TryGetValue("k", out _).Should().BeTrue();

            clock.Advance(TimeSpan.FromSeconds(2));

            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Fact]
        public void TryGetValue_SlidingExpirationWithReads_EachReadPushesTheExpiryForward()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, slidingExpiration: true);
            cache.TryAdd("k", 1);

            for (int i = 0; i < 3; i++)
            {
                clock.Advance(TimeToLive - TimeSpan.FromSeconds(1));
                cache.TryGetValue("k", out _).Should().BeTrue();
            }
        }

        [Fact]
        public void TryGetValue_SlidingExpirationWithoutReads_ReturnsFalseAfterTimeToLive()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, slidingExpiration: true);
            cache.TryAdd("k", 1);
            clock.Advance(TimeToLive - TimeSpan.FromSeconds(1));
            cache.TryGetValue("k", out _).Should().BeTrue();

            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));

            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void ContainsKey_WallClockCorrected_EntryStillExpiresAfterTimeToLive(int hours)
        {
            CorrectableClock clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("k", 1);

            clock.Correction = TimeSpan.FromHours(hours);
            clock.Advance(TimeToLive - TimeSpan.FromSeconds(1));
            bool liveBeforeTimeToLive = cache.ContainsKey("k");
            clock.Advance(TimeSpan.FromSeconds(2));
            bool liveAfterTimeToLive = cache.ContainsKey("k");

            liveBeforeTimeToLive.Should().BeTrue();
            liveAfterTimeToLive.Should().BeFalse();
        }

        [Theory]
        [InlineData(CacheEvictionPolicy.LeastRecentlyUsed)]
        [InlineData(CacheEvictionPolicy.OldestCreated)]
        public void TryAdd_WallClockSetBackBetweenAdds_StillEvictsTheOldestEntry(CacheEvictionPolicy policy)
        {
            CorrectableClock clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: policy);
            cache.TryAdd("A", 1);
            clock.Correction = TimeSpan.FromHours(-1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            cache.TryAdd("C", 3);

            cache.Keys.Should().BeEquivalentTo(["B", "C"]);
        }

        [Theory]
        [InlineData(CacheEvictionPolicy.LeastRecentlyUsed)]
        [InlineData(CacheEvictionPolicy.OldestCreated)]
        public void TryAdd_WallClockSetForwardBeforeEvicting_EvictsOnlyTheOldestEntry(CacheEvictionPolicy policy)
        {
            CorrectableClock clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: policy);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            clock.Correction = TimeSpan.FromHours(1);

            cache.TryAdd("C", 3);

            cache.Keys.Should().BeEquivalentTo(["B", "C"]);
        }

        [Fact]
        public async Task Sweep_ExpiredEntryNeverRead_IsRemovedWithinOneEvictionInterval()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, evictionInterval: SweepInterval);
            cache.TryAdd("k", 1);

            clock.Advance(TimeToLive + SweepInterval);
            await WaitUntilAsync(() => cache.Count == 0);

            cache.ContainsKey("k").Should().BeFalse();
        }

        [Fact]
        public async Task Sweep_EntryReadBeforeExpiringAndNotReadAgain_IsRemoved()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, slidingExpiration: true, evictionInterval: SweepInterval);
            cache.TryAdd("k", 1);
            clock.Advance(TimeSpan.FromSeconds(30));
            cache.TryGetValue("k", out _).Should().BeTrue();

            clock.Advance(TimeToLive + SweepInterval);
            await WaitUntilAsync(() => cache.Count == 0);

            cache.ContainsKey("k").Should().BeFalse();
        }

        [Fact]
        public async Task Sweep_LiveEntry_SurvivesWhileExpiredOneIsRemoved()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, evictionInterval: SweepInterval);
            cache.TryAdd("expired", 1);
            clock.Advance(TimeSpan.FromSeconds(40));
            cache.TryAdd("live", 2);

            clock.Advance(TimeSpan.FromSeconds(30));
            await WaitUntilAsync(() => cache.Count == 1);

            cache.Keys.Should().Equal("live");
            cache.TryGetValue("live", out int value).Should().BeTrue();
            value.Should().Be(2);
        }

        [Fact]
        public void Count_ExpiredEntryBeforeSweep_StillIncludesIt()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("k", 1);

            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));

            cache.Count.Should().Be(1);
        }

        [Fact]
        public void Constructor_InfiniteTimeToLive_EntryNeverExpires()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, timeToLive: Timeout.InfiniteTimeSpan);
            cache.TryAdd("k", 1);

            clock.Advance(TimeSpan.FromDays(3650));

            cache.TryGetValue("k", out int value).Should().BeTrue();
            value.Should().Be(1);
            cache.Count.Should().Be(1);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-2)]
        [InlineData(-60000)]
        public void Constructor_NonPositiveTimeToLive_ThrowsArgumentOutOfRange(int milliseconds)
        {
            MemoryCacheOptions options = new(TimeToLive: TimeSpan.FromMilliseconds(milliseconds));

            Action act = () => new MemoryCache<string, int>(options).Dispose();

            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-60000)]
        public void Constructor_NonPositiveEvictionInterval_ThrowsArgumentOutOfRange(int milliseconds)
        {
            MemoryCacheOptions options = new(EvictionInterval: TimeSpan.FromMilliseconds(milliseconds));

            Action act = () => new MemoryCache<string, int>(options).Dispose();

            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Theory]
        [InlineData(500 * TimeSpan.TicksPerDay)]
        [InlineData(long.MaxValue)]
        public void Constructor_TimeToLiveBeyondTheTimerRange_ClampsTheDefaultEvictionInterval(long ticks)
        {
            MemoryCacheOptions options = new(TimeToLive: TimeSpan.FromTicks(ticks), TimeProvider: new FakeTimeProvider());

            using MemoryCache<string, int> cache = new(options);

            cache.EvictionInterval.Should().Be(TimeSpan.FromMilliseconds(uint.MaxValue - 1));
            cache.TryAdd("k", 1).Should().BeTrue();
            cache.ContainsKey("k").Should().BeTrue();
        }

        [Theory]
        [InlineData(1)]
        [InlineData((uint.MaxValue - 1L) * TimeSpan.TicksPerMillisecond + TimeSpan.TicksPerMillisecond)]
        [InlineData(long.MaxValue)]
        public void Constructor_EvictionIntervalOutsideTheTimerRange_ThrowsArgumentOutOfRangeForOptions(long ticks)
        {
            MemoryCacheOptions options = new(EvictionInterval: TimeSpan.FromTicks(ticks));

            Action act = () => new MemoryCache<string, int>(options).Dispose();

            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("options");
        }

        [Theory]
        [InlineData(TimeSpan.TicksPerMillisecond)]
        [InlineData((uint.MaxValue - 1L) * TimeSpan.TicksPerMillisecond)]
        public void Constructor_EvictionIntervalAtTheTimerLimits_CreatesTheCache(long ticks)
        {
            MemoryCacheOptions options = new(EvictionInterval: TimeSpan.FromTicks(ticks), TimeProvider: new FakeTimeProvider());

            using MemoryCache<string, int> cache = new(options);

            cache.EvictionInterval.Should().Be(TimeSpan.FromTicks(ticks));
        }

        #endregion

        #region Views

        [Fact]
        public void ContainsKey_PresentKey_ReturnsTrue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("k", 1);

            cache.ContainsKey("k").Should().BeTrue();
        }

        [Fact]
        public void ContainsKey_MissingKey_ReturnsFalse()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());

            cache.ContainsKey("k").Should().BeFalse();
        }

        [Fact]
        public void ContainsKey_ExpiredKeyBeforeSweep_ReturnsFalse()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("k", 1);

            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));

            cache.ContainsKey("k").Should().BeFalse();
        }

        [Fact]
        public void Keys_ExpiredKeyBeforeSweep_LeavesItOut()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("old", 1);
            clock.Advance(TimeSpan.FromSeconds(40));
            cache.TryAdd("new", 2);

            clock.Advance(TimeSpan.FromSeconds(30));

            cache.Keys.Should().Equal("new");
        }

        [Fact]
        public void Values_ExpiredValueBeforeSweep_LeavesItOut()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock);
            cache.TryAdd("old", 1);
            clock.Advance(TimeSpan.FromSeconds(40));
            cache.TryAdd("new", 2);

            clock.Advance(TimeSpan.FromSeconds(30));

            cache.Values.Should().Equal(2);
        }

        [Fact]
        public async Task Views_KeyWithRunningFactory_IsAbsentFromEveryView()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            bool contains = cache.ContainsKey("k");
            int count = cache.Count;
            string[] keys = cache.Keys;
            int[] values = cache.Values;
            bool found = cache.TryGetValue("k", out _);
            factory.Release();
            await waiter;

            contains.Should().BeFalse();
            count.Should().Be(0);
            keys.Should().BeEmpty();
            values.Should().BeEmpty();
            found.Should().BeFalse();
        }

        #endregion

        #region Clear

        [Fact]
        public void Clear_CacheWithEntries_RemovesEveryEntry()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.TryAdd("a", 1);
            cache.TryAdd("b", 2);

            cache.Clear();

            cache.Count.Should().Be(0);
            cache.TryGetValue("a", out _).Should().BeFalse();
            cache.TryGetValue("b", out _).Should().BeFalse();
        }

        [Fact]
        public async Task Clear_FactoryRunning_CompletesItsWaitersAndDoesNotCacheTheValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            cache.Clear();
            factory.Release();

            (await waiter).Should().Be(1);
            cache.Count.Should().Be(0);
            cache.TryGetValue("k", out _).Should().BeFalse();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public async Task Clear_WhileTheCreatedValueIsBeingCached_ValueDoesNotStayCached(int step)
        {
            bool cached = await IsCachedAfterInvalidationDuringCreationAsync(step, (cache, _) => cache.Clear());

            cached.Should().BeFalse();
        }

        #endregion

        #region Capacity

        [Fact]
        public void TryAdd_ZeroCapacityWithThrowIfCapacityExceeded_AcceptsAnyNumberOfEntries()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 0, throwIfCapacityExceeded: true);

            for (int i = 0; i < 100; i++)
            {
                cache.TryAdd(i.ToString(), i).Should().BeTrue();
            }

            cache.Count.Should().Be(100);
        }

        [Fact]
        public async Task GetOrCreateAsync_ZeroCapacityWithThrowIfCapacityExceeded_CreatesTheValue()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 0, throwIfCapacityExceeded: true);

            int value = await cache.GetOrCreateAsync("k", _ => Immediate(1));

            value.Should().Be(1);
        }

        [Fact]
        public void Constructor_NegativeCapacity_ThrowsArgumentOutOfRange()
        {
            MemoryCacheOptions options = new(Capacity: -1);

            Action act = () => new MemoryCache<string, int>(options).Dispose();

            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Fact]
        public void TryAdd_FullCacheWithThrowIfCapacityExceeded_ThrowsInvalidOperationAndKeepsEntries()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 2, throwIfCapacityExceeded: true);
            cache.TryAdd("A", 1);
            cache.TryAdd("B", 2);

            Action act = () => cache.TryAdd("C", 3);

            act.Should().Throw<InvalidOperationException>();
            cache.Keys.Should().BeEquivalentTo(["A", "B"]);
        }

        [Fact]
        public async Task GetOrCreateAsync_FullCacheWithThrowIfCapacityExceeded_ThrowsInvalidOperationWithoutInvokingFactory()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 1, throwIfCapacityExceeded: true);
            cache.TryAdd("A", 1);
            int calls = 0;

            Func<Task> act = async () => await cache.GetOrCreateAsync("B", _ => { calls++; return Immediate(2); });

            await act.Should().ThrowAsync<InvalidOperationException>();
            calls.Should().Be(0);
        }

        [Fact]
        public void TryAdd_FullCacheWithThrowIfCapacityExceededAndExistingKey_ReturnsFalseWithoutThrowing()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 1, throwIfCapacityExceeded: true);
            cache.TryAdd("A", 1);

            bool added = cache.TryAdd("A", 2);

            added.Should().BeFalse();
        }

        [Fact]
        public void TryAdd_FullCacheWithOnlyExpiredEntriesAndThrowIfCapacityExceeded_AddsTheValue()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 1, throwIfCapacityExceeded: true);
            cache.TryAdd("A", 1);
            clock.Advance(TimeToLive + TimeSpan.FromSeconds(1));

            bool added = cache.TryAdd("B", 2);

            added.Should().BeTrue();
            cache.Keys.Should().Equal("B");
        }

        [Fact]
        public async Task GetOrCreateAsync_CacheFillsWhileFactoryRunsWithThrowIfCapacityExceeded_EveryWaiterGetsInvalidOperationAndValueIsDiscarded()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 1, throwIfCapacityExceeded: true);
            ControlledFactory factory = new(1);
            Task<int>[] waiters = Enumerable.Range(0, 3)
                .Select(_ => cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask())
                .ToArray();
            await factory.Started;
            cache.TryAdd("A", 10).Should().BeTrue();

            factory.Release();
            Exception?[] errors = await Task.WhenAll(waiters.Select(CatchAsync));

            errors.Should().AllBeOfType<InvalidOperationException>();
            cache.Keys.Should().Equal("A");
        }

        [Fact]
        public void TryAdd_ConcurrentAddsWithThrowIfCapacityExceeded_NeverExceedCapacity()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 5, throwIfCapacityExceeded: true);

            System.Threading.Tasks.Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            {
                try
                {
                    cache.TryAdd(i.ToString(), i);
                }
                catch (InvalidOperationException)
                {
                    // Expected once the cache is full.
                }
            });

            cache.Count.Should().Be(5);
        }

        [Fact]
        public void TryAdd_ConcurrentAddsWithEviction_NeverExceedCapacity()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 5);

            System.Threading.Tasks.Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => cache.TryAdd(i.ToString(), i));

            cache.Count.Should().Be(5);
        }

        [Fact]
        public void TryAdd_LeastRecentlyUsedPolicy_EvictsTheEntryNotReadForLongest()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: CacheEvictionPolicy.LeastRecentlyUsed);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryGetValue("A", out _);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            cache.TryAdd("C", 3);

            cache.Keys.Should().BeEquivalentTo(["A", "C"]);
        }

        [Fact]
        public async Task GetOrCreateAsync_LeastRecentlyUsedPolicy_EvictsTheEntryNotReadForLongest()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: CacheEvictionPolicy.LeastRecentlyUsed);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryGetValue("A", out _);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            await cache.GetOrCreateAsync("C", _ => Immediate(3));

            cache.Keys.Should().BeEquivalentTo(["A", "C"]);
        }

        [Fact]
        public void TryAdd_OldestCreatedPolicy_EvictsTheFirstEntryAddedEvenIfRecentlyRead()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: CacheEvictionPolicy.OldestCreated);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryGetValue("A", out _);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            cache.TryAdd("C", 3);

            cache.Keys.Should().BeEquivalentTo(["B", "C"]);
        }

        [Fact]
        public async Task GetOrCreateAsync_OldestCreatedPolicy_EvictsTheFirstEntryAddedEvenIfRecentlyRead()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: CacheEvictionPolicy.OldestCreated);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryGetValue("A", out _);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            await cache.GetOrCreateAsync("C", _ => Immediate(3));

            cache.Keys.Should().BeEquivalentTo(["B", "C"]);
        }

        [Fact]
        public void TryAdd_OldestCreatedPolicyAfterRemoveAndReAdd_EvictsTheOldestNotTheReAddedKey()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 2, policy: CacheEvictionPolicy.OldestCreated);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryAdd("B", 2);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            cache.TryRemove("A", out _);
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            cache.TryAdd("C", 3);

            cache.Keys.Should().BeEquivalentTo(["A", "C"]);
        }

        [Fact]
        public async Task TryAdd_FactoryRunning_DoesNotCountTheRunningFactoryTowardCapacity()
        {
            using MemoryCache<string, int> cache = NewCache(new FakeTimeProvider(), capacity: 2, throwIfCapacityExceeded: true);
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("running", factory.CreateAsync).AsTask();
            await factory.Started;

            bool addedA = cache.TryAdd("A", 1);
            bool addedB = cache.TryAdd("B", 2);
            factory.Release();
            await CatchAsync(waiter);

            addedA.Should().BeTrue();
            addedB.Should().BeTrue();
            cache.Count.Should().Be(2);
        }

        [Fact]
        public async Task TryAdd_FactoryRunningAndCacheFull_EvictsAnEntryAndLeavesTheRunningFactoryAlone()
        {
            FakeTimeProvider clock = new();
            using MemoryCache<string, int> cache = NewCache(clock, capacity: 1, policy: CacheEvictionPolicy.LeastRecentlyUsed);
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("running", factory.CreateAsync).AsTask();
            await factory.Started;
            cache.TryAdd("A", 1);
            clock.Advance(TimeSpan.FromMilliseconds(1));

            cache.TryAdd("B", 2);
            factory.Release();

            (await waiter).Should().Be(1);
            cache.Keys.Should().Equal("running");
        }

        #endregion

        #region Dispose

        [Fact]
        public async Task Dispose_WaiterOnFactoryHonouringTheToken_CompletesWithOperationCanceled()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateHonouringTokenAsync).AsTask();
            await factory.Started;

            cache.Dispose();
            Exception? error = await CatchAsync(waiter);

            error.Should().BeAssignableTo<OperationCanceledException>();
        }

        [Fact]
        public async Task Dispose_WaiterOnFactoryIgnoringTheToken_GetsTheValue()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            cache.Dispose();
            factory.Release();

            (await waiter).Should().Be(1);
        }

        [Fact]
        public async Task Dispose_FactoryStillRunning_ReturnsWithoutWaitingForIt()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            ControlledFactory factory = new(1);
            Task<int> waiter = cache.GetOrCreateAsync("k", factory.CreateAsync).AsTask();
            await factory.Started;

            cache.Dispose();

            waiter.IsCompleted.Should().BeFalse();
            factory.Release();
            await waiter;
        }

        [Fact]
        public async Task Dispose_CancellationCallbackThrows_ReleasesTheEntriesAndTheSweepTimer()
        {
            TimerTrackingClock clock = new();
            MemoryCache<string, object> cache = new(new MemoryCacheOptions(TimeToLive: TimeToLive, EvictionInterval: NoSweep, TimeProvider: clock));
            WeakReference entryValue = AddTrackedValue(cache);
            TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            async ValueTask<object> Create(CancellationToken token)
            {
                token.Register(() => throw new InvalidOperationException("boom"));
                started.SetResult();
                await release.Task;
                return new object();
            }

            Task<object> waiter = cache.GetOrCreateAsync("running", Create).AsTask();
            await started.Task;

            Action act = cache.Dispose;

            act.Should().Throw<AggregateException>();
            GC.Collect();
            entryValue.IsAlive.Should().BeFalse();
            clock.TimerDisposed.Should().BeTrue();
            release.SetResult();
            await waiter;
        }

        [Fact]
        public async Task Dispose_CancellationCallbackThrows_ReleasesTheRunningFactory()
        {
            MemoryCache<string, object> cache = new(new MemoryCacheOptions(TimeToLive: TimeToLive, EvictionInterval: NoSweep, TimeProvider: new FakeTimeProvider()));
            TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            WeakReference factoryState = StartTrackedFactory(cache, started);
            await started.Task;

            Action act = cache.Dispose;

            act.Should().Throw<AggregateException>();
            // The factory's thread may still be on its way to the await: collect until it has let go.
            await WaitUntilAsync(() =>
            {
                GC.Collect();
                return !factoryState.IsAlive;
            });
            GC.KeepAlive(cache);
        }

        [Fact]
        public void Dispose_CalledTwice_DoesNotThrow()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = cache.Dispose;

            act.Should().NotThrow();
        }

        [Fact]
        public async Task GetOrCreateAsync_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Func<Task> act = async () => await cache.GetOrCreateAsync("k", _ => Immediate(1));

            await act.Should().ThrowAsync<ObjectDisposedException>();
        }

        [Fact]
        public void TryGetValue_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = () => cache.TryGetValue("k", out _);

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void TryAdd_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = () => cache.TryAdd("k", 1);

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void Count_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Func<int> act = () => cache.Count;

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void TryUpdate_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = () => cache.TryUpdate("k", 1);

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void TryRemove_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = () => cache.TryRemove("k", out _);

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void ContainsKey_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = () => cache.ContainsKey("k");

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void Clear_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Action act = cache.Clear;

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void Keys_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Func<string[]> act = () => cache.Keys;

            act.Should().Throw<ObjectDisposedException>();
        }

        [Fact]
        public void Values_AfterDispose_ThrowsObjectDisposed()
        {
            MemoryCache<string, int> cache = NewCache(new FakeTimeProvider());
            cache.Dispose();

            Func<int[]> act = () => cache.Values;

            act.Should().Throw<ObjectDisposedException>();
        }

        #endregion
    }
}
