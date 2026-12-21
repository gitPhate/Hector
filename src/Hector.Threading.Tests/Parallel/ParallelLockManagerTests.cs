using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Threading.Parallel;

namespace Hector.Threading.Tests.Parallel
{
    public class ParallelLockManagerTests
    {
        private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

        [Fact]
        public async Task ExecuteLockedCallAsync_ActionReturnsValue_ReturnsActionResult()
        {
            using ParallelLockManager<string> manager = new();

            int result = await manager.ExecuteLockedCallAsync("key", () => Task.FromResult(42));

            result.Should().Be(42);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_ConcurrentCallsOnSameKey_NeverOverlap()
        {
            using ParallelLockManager<string> manager = new();
            ConcurrencyProbe probe = new();
            TaskCompletionSource gate = NewGate();

            Task[] calls = new Task[10];
            for (int i = 0; i < calls.Length; i++)
            {
                calls[i] = manager.ExecuteLockedCallAsync("key", async () =>
                {
                    await probe.RunAsync(gate.Task);
                    return 0;
                });
            }
            gate.SetResult();
            await Task.WhenAll(calls).WaitAsync(TestTimeout);

            probe.Peak.Should().Be(1);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_KeyHeldByAnotherCall_DifferentKeyCompletes()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "A");

            int result = await manager.ExecuteLockedCallAsync("B", () => Task.FromResult(7)).WaitAsync(TestTimeout);

            result.Should().Be(7);
            await holder.CompleteAsync();
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_ActionThrows_PropagatesExceptionAndNextCallAcquiresLock()
        {
            using ParallelLockManager<string> manager = new();

            Func<Task> failing = () => manager.ExecuteLockedCallAsync<int>("key", () => throw new InvalidOperationException("boom"));
            await failing.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");

            int next = await manager.ExecuteLockedCallAsync("key", () => Task.FromResult(1)).WaitAsync(TestTimeout);
            next.Should().Be(1);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_KeyHeldPastTimeout_ThrowsTimeoutExceptionWithoutRunningAction()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "key");
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("key", () => { invoked = true; return Task.FromResult(0); }, TimeSpan.FromMilliseconds(50));

            await act.Should().ThrowAsync<TimeoutException>();
            invoked.Should().BeFalse();
            await holder.CompleteAsync();
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_KeyHeldPastTimeoutSeconds_ThrowsTimeoutExceptionWithoutRunningAction()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "key");
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("key", () => { invoked = true; return Task.FromResult(0); }, 0);

            await act.Should().ThrowAsync<TimeoutException>();
            invoked.Should().BeFalse();
            await holder.CompleteAsync();
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_CancelledWhileWaiting_ThrowsOperationCanceledAndKeepsLockExclusive()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "key");
            using CancellationTokenSource cts = new();

            Task<int> cancelled = manager.ExecuteLockedCallAsync("key", () => Task.FromResult(0), ctoken: cts.Token);
            cts.Cancel();
            Func<Task> act = () => cancelled;
            await act.Should().ThrowAsync<OperationCanceledException>();

            bool followingEntered = false;
            Task<int> following = manager.ExecuteLockedCallAsync("key", () => { followingEntered = true; return Task.FromResult(1); });
            followingEntered.Should().BeFalse();

            await holder.CompleteAsync();
            (await following.WaitAsync(TestTimeout)).Should().Be(1);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_CallsOnSeveralKeysSucceed_TracksNoKeys()
        {
            using ParallelLockManager<string> manager = new();

            await manager.ExecuteLockedCallAsync("a", () => Task.FromResult(1));
            await manager.ExecuteLockedCallAsync("b", () => Task.FromResult(2));
            await manager.ExecuteLockedCallAsync("c", () => Task.FromResult(3));

            manager.TrackedKeyCount.Should().Be(0);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_ActionsThrowOnSeveralKeys_TracksNoKeys()
        {
            using ParallelLockManager<string> manager = new();

            foreach (string key in new[] { "a", "b", "c" })
            {
                Func<Task> act = () => manager.ExecuteLockedCallAsync<int>(key, () => throw new InvalidOperationException());
                await act.Should().ThrowAsync<InvalidOperationException>();
            }

            manager.TrackedKeyCount.Should().Be(0);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_CallsTimeOutOnSeveralKeys_TracksNoKeys()
        {
            using ParallelLockManager<string> manager = new();
            Holder holderA = await Holder.StartAsync(manager, "a");
            Holder holderB = await Holder.StartAsync(manager, "b");

            foreach (string key in new[] { "a", "b" })
            {
                Func<Task> act = () => manager.ExecuteLockedCallAsync(key, () => Task.FromResult(0), TimeSpan.FromMilliseconds(20));
                await act.Should().ThrowAsync<TimeoutException>();
            }
            await holderA.CompleteAsync();
            await holderB.CompleteAsync();

            manager.TrackedKeyCount.Should().Be(0);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_CallsCancelledOnSeveralKeys_TracksNoKeys()
        {
            using ParallelLockManager<string> manager = new();
            Holder holderA = await Holder.StartAsync(manager, "a");
            Holder holderB = await Holder.StartAsync(manager, "b");
            using CancellationTokenSource cts = new();
            cts.Cancel();

            foreach (string key in new[] { "a", "b" })
            {
                Func<Task> act = () => manager.ExecuteLockedCallAsync(key, () => Task.FromResult(0), ctoken: cts.Token);
                await act.Should().ThrowAsync<OperationCanceledException>();
            }
            await holderA.CompleteAsync();
            await holderB.CompleteAsync();

            manager.TrackedKeyCount.Should().Be(0);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_KeyHeldWithAnotherCallWaiting_TracksOneKey()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "key");
            Task<int> waiting = manager.ExecuteLockedCallAsync("key", () => Task.FromResult(1));

            manager.TrackedKeyCount.Should().Be(1);

            await holder.CompleteAsync();
            await waiting.WaitAsync(TestTimeout);
            manager.TrackedKeyCount.Should().Be(0);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_KeyReusedAfterItsEntryWasRemoved_NeverRunsTwoActionsAtOnce()
        {
            using ParallelLockManager<string> manager = new();
            ConcurrencyProbe probe = new();

            for (int i = 0; i < 50; i++)
            {
                await manager.ExecuteLockedCallAsync("key", () => Task.FromResult(0));
                manager.TrackedKeyCount.Should().Be(0);

                TaskCompletionSource gate = NewGate();
                Task first = manager.ExecuteLockedCallAsync("key", async () => { await probe.RunAsync(gate.Task); return 0; });
                Task second = manager.ExecuteLockedCallAsync("key", async () => { await probe.RunAsync(gate.Task); return 0; });
                gate.SetResult();
                await Task.WhenAll(first, second).WaitAsync(TestTimeout);
            }

            probe.Peak.Should().Be(1);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_AfterDisposeOnKeySeenBefore_ThrowsObjectDisposedExceptionWithoutRunningAction()
        {
            ParallelLockManager<string> manager = new();
            await manager.ExecuteLockedCallAsync("key", () => Task.FromResult(0));
            manager.Dispose();
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("key", () => { invoked = true; return Task.FromResult(0); });

            await act.Should().ThrowAsync<ObjectDisposedException>();
            invoked.Should().BeFalse();
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_AfterDisposeOnNewKey_ThrowsObjectDisposedExceptionWithoutRunningAction()
        {
            ParallelLockManager<string> manager = new();
            manager.Dispose();
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("new", () => { invoked = true; return Task.FromResult(0); });

            await act.Should().ThrowAsync<ObjectDisposedException>();
            invoked.Should().BeFalse();
        }

        [Fact]
        public async Task Dispose_CallHoldingKeyAndCallWaiting_BothCompleteNormallyInOrder()
        {
            ParallelLockManager<string> manager = new();
            List<string> order = [];
            TaskCompletionSource entered = NewGate();
            TaskCompletionSource release = NewGate();

            Task holding = manager.ExecuteLockedCallAsync("key", async () =>
            {
                order.Add("holder start");
                entered.SetResult();
                await release.Task;
                order.Add("holder end");
                return 0;
            });
            await entered.Task.WaitAsync(TestTimeout);
            Task waiting = manager.ExecuteLockedCallAsync("key", () =>
            {
                order.Add("waiter");
                return Task.FromResult(0);
            });

            manager.Dispose();
            release.SetResult();
            await Task.WhenAll(holding, waiting).WaitAsync(TestTimeout);

            order.Should().Equal("holder start", "holder end", "waiter");
        }

        [Fact]
        public void Dispose_CalledTwice_DoesNotThrow()
        {
            ParallelLockManager<string> manager = new();
            manager.Dispose();

            Action act = manager.Dispose;

            act.Should().NotThrow();
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_MaxConcurrencyPerKeyIsThree_RunsThreeActionsAtOnceOnOneKey()
        {
            using ParallelLockManager<string> manager = new(maxConcurrencyPerKey: 3);
            ConcurrencyProbe probe = new();
            TaskCompletionSource gate = NewGate();

            Task[] calls = new Task[10];
            for (int i = 0; i < calls.Length; i++)
            {
                calls[i] = manager.ExecuteLockedCallAsync("key", async () =>
                {
                    await probe.RunAsync(gate.Task);
                    return 0;
                });
            }
            gate.SetResult();
            await Task.WhenAll(calls).WaitAsync(TestTimeout);

            probe.Peak.Should().Be(3);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void Constructor_MaxConcurrencyPerKeyBelowOne_ThrowsArgumentOutOfRangeException(int maxConcurrencyPerKey)
        {
            Action act = () => _ = new ParallelLockManager<string>(maxConcurrencyPerKey);

            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("maxConcurrencyPerKey");
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_ZeroTimeoutOnHeldKey_ThrowsTimeoutExceptionAtOnce()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "key");
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("key", () => { invoked = true; return Task.FromResult(0); }, TimeSpan.Zero);

            await act.Should().ThrowAsync<TimeoutException>();
            invoked.Should().BeFalse();
            await holder.CompleteAsync();
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_ZeroTimeoutOnFreeKey_RunsAction()
        {
            using ParallelLockManager<string> manager = new();

            int result = await manager.ExecuteLockedCallAsync("key", () => Task.FromResult(5), TimeSpan.Zero);

            result.Should().Be(5);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_InfiniteTimeoutOnHeldKey_WaitsForHolder()
        {
            using ParallelLockManager<string> manager = new();
            Holder holder = await Holder.StartAsync(manager, "key");

            Task<int> waiting = manager.ExecuteLockedCallAsync("key", () => Task.FromResult(9), Timeout.InfiniteTimeSpan);
            await holder.CompleteAsync();

            (await waiting.WaitAsync(TestTimeout)).Should().Be(9);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_NegativeTimeout_ThrowsArgumentOutOfRangeExceptionWithoutRunningAction()
        {
            using ParallelLockManager<string> manager = new();
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("key", () => { invoked = true; return Task.FromResult(0); }, TimeSpan.FromSeconds(-2));

            await act.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("timeout");
            invoked.Should().BeFalse();
            manager.TrackedKeyCount.Should().Be(0);
        }

        [Fact]
        public async Task ExecuteLockedCallAsync_NegativeTimeoutSeconds_ThrowsArgumentOutOfRangeExceptionWithoutRunningAction()
        {
            using ParallelLockManager<string> manager = new();
            bool invoked = false;

            Func<Task> act = () => manager.ExecuteLockedCallAsync("key", () => { invoked = true; return Task.FromResult(0); }, -1);

            await act.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("timeoutSeconds");
            invoked.Should().BeFalse();
            manager.TrackedKeyCount.Should().Be(0);
        }

        private static TaskCompletionSource NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Tracks how many actions run at the same time.</summary>
        private sealed class ConcurrencyProbe
        {
            private int _current;
            private int _peak;

            public int Peak => Volatile.Read(ref _peak);

            public async Task RunAsync(Task gate)
            {
                int now = Interlocked.Increment(ref _current);
                int seen;
                while (now > (seen = Volatile.Read(ref _peak)))
                {
                    Interlocked.CompareExchange(ref _peak, now, seen);
                }

                try
                {
                    await gate;
                }
                finally
                {
                    Interlocked.Decrement(ref _current);
                }
            }
        }

        /// <summary>A call that holds a key until <see cref="CompleteAsync"/> is called.</summary>
        private sealed class Holder
        {
            private readonly TaskCompletionSource _release = NewGate();
            private Task<int> _call = Task.FromResult(0);

            public static async Task<Holder> StartAsync(ParallelLockManager<string> manager, string key)
            {
                Holder holder = new();
                TaskCompletionSource entered = NewGate();
                holder._call = manager.ExecuteLockedCallAsync(key, async () =>
                {
                    entered.SetResult();
                    await holder._release.Task;
                    return 0;
                });
                await entered.Task.WaitAsync(TestTimeout);
                return holder;
            }

            public async Task CompleteAsync()
            {
                _release.TrySetResult();
                await _call.WaitAsync(TestTimeout);
            }
        }
    }
}
