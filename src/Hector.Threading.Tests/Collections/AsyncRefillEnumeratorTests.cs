using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Threading.Collections;

namespace Hector.Threading.Tests.Collections
{
    public class AsyncRefillEnumeratorTests
    {
        [Fact]
        public async Task GetNextValueAsync_ConcurrentCalls_ReturnsEachValueThreeTimes()
        {
            static Task<long[]> getDataAsync(int n) =>
                Enumerable.Range(1, n).Select(x => (long)x).ToArray().AsResultTask();

            AsyncRefillEnumerator<long> enumerator = new(getDataAsync, 10);

            var tasks = Enumerable.Range(0, 30).Select(_ => enumerator.GetNextValueAsync().AsTask());
            long[] values = await Task.WhenAll(tasks);

            var grouped = values.GroupBy(n => n).ToArray();
            grouped.Should().HaveCount(10);
            grouped.Should().OnlyContain(g => g.Key >= 1 && g.Key <= 10);
            grouped.Should().OnlyContain(g => g.Count() == 3);
        }

        [Fact]
        public async Task GetNextValueAsync_Sequential_ReturnsValuesInFactoryOrder()
        {
            AsyncRefillEnumerator<int> enumerator = new(n => Enumerable.Range(1, n).ToArray().AsResultTask(), 3);

            List<int> values = [];
            for (int i = 0; i < 3; i++)
            {
                values.Add(await enumerator.GetNextValueAsync());
            }

            values.Should().Equal(1, 2, 3);
        }

        [Fact]
        public async Task GetNextValueAsync_Called_PassesWindowSizeToFactory()
        {
            int? receivedWindowSize = null;
            AsyncRefillEnumerator<int> enumerator = new(n =>
            {
                receivedWindowSize = n;
                return new[] { 1 }.AsResultTask();
            }, 7);

            await enumerator.GetNextValueAsync();

            receivedWindowSize.Should().Be(7);
        }

        [Fact]
        public async Task GetNextValueAsync_WindowExhausted_RefillsFromFactory()
        {
            int batch = 0;
            AsyncRefillEnumerator<int> enumerator = new(n =>
            {
                batch++;
                return Enumerable.Repeat(batch, n).ToArray().AsResultTask();
            }, 2);

            List<int> values = [];
            for (int i = 0; i < 5; i++)
            {
                values.Add(await enumerator.GetNextValueAsync());
            }

            values.Should().Equal(1, 1, 2, 2, 3);
        }

        [Fact]
        public async Task GetNextValueAsync_FactoryReturnsNoItems_ThrowsInvalidOperationException()
        {
            int calls = 0;
            AsyncRefillEnumerator<int> enumerator = new(_ =>
            {
                calls++;
                return Array.Empty<int>().AsResultTask();
            }, 5);

            Func<Task> act = async () => await enumerator.GetNextValueAsync();

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("Unable to generate more values");
            calls.Should().Be(1);
        }

        [Fact]
        public async Task GetNextValueAsync_FactoryThrows_PropagatesException()
        {
            AsyncRefillEnumerator<int> enumerator = new(_ => throw new ApplicationException("boom"), 5);

            Func<Task> act = async () => await enumerator.GetNextValueAsync();

            await act.Should().ThrowAsync<ApplicationException>().WithMessage("boom");
        }

        [Fact]
        public async Task GetNextValueAsync_FactoryFailsOnce_RetriesOnNextCall()
        {
            int calls = 0;
            AsyncRefillEnumerator<int> enumerator = new(_ => ++calls == 1
                ? Task.FromException<int[]>(new ApplicationException("boom"))
                : new[] { 42 }.AsResultTask(), 1);

            Func<Task> act = async () => await enumerator.GetNextValueAsync();

            await act.Should().ThrowAsync<ApplicationException>().WithMessage("boom");
            (await enumerator.GetNextValueAsync()).Should().Be(42);
            calls.Should().Be(2);
        }

        [Fact]
        public async Task GetNextValueAsync_RefillFailsWithCallerQueued_QueuedCallerRetries()
        {
            int calls = 0;
            TaskCompletionSource<int[]> refill = new();
            AsyncRefillEnumerator<int> enumerator = new(_ => ++calls == 1 ? refill.Task : new[] { 42 }.AsResultTask(), 1);

            Task<int> failing = enumerator.GetNextValueAsync().AsTask();
            Task<int> queued = enumerator.GetNextValueAsync().AsTask();
            refill.SetException(new ApplicationException("boom"));

            await FluentActions.Awaiting(() => failing).Should().ThrowAsync<ApplicationException>();
            (await queued).Should().Be(42);
        }

        [Fact]
        public void Constructor_NullFactory_ThrowsArgumentNullException()
        {
            Action act = () => _ = new AsyncRefillEnumerator<int>(null!, 1);

            act.Should().Throw<ArgumentNullException>().WithParameterName("factory");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void Constructor_NonPositiveWindowSize_ThrowsArgumentOutOfRangeException(int windowSize)
        {
            Action act = () => _ = new AsyncRefillEnumerator<int>(n => new int[n].AsResultTask(), windowSize);

            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("windowSize");
        }

        [Fact]
        public async Task GetNextValueAsync_MoreCallersThanWindow_ReturnsValueToEveryCaller()
        {
            int calls = 0;
            AsyncRefillEnumerator<int> enumerator = new(async n =>
            {
                Interlocked.Increment(ref calls);
                await Task.Delay(5);
                return new int[n];
            }, 5);

            var tasks = Enumerable.Range(0, 100).Select(_ => enumerator.GetNextValueAsync().AsTask());

            (await Task.WhenAll(tasks)).Should().HaveCount(100);
            calls.Should().Be(20);
        }

        [Fact]
        public async Task GetNextValueAsync_TokenAlreadyCancelled_ThrowsWithoutCallingFactory()
        {
            int calls = 0;
            AsyncRefillEnumerator<int> enumerator = new(_ =>
            {
                calls++;
                return new[] { 1 }.AsResultTask();
            }, 1);

            Func<Task> act = async () => await enumerator.GetNextValueAsync(new CancellationToken(canceled: true));

            await act.Should().ThrowAsync<OperationCanceledException>();
            calls.Should().Be(0);
        }

        [Fact]
        public async Task GetNextValueAsync_TokenCancelledWithBufferedItems_ThrowsWithoutConsumingItem()
        {
            AsyncRefillEnumerator<int> enumerator = new(n => Enumerable.Range(1, n).ToArray().AsResultTask(), 3);
            await enumerator.GetNextValueAsync();

            Func<Task> act = async () => await enumerator.GetNextValueAsync(new CancellationToken(canceled: true));

            await act.Should().ThrowAsync<OperationCanceledException>();
            (await enumerator.GetNextValueAsync()).Should().Be(2);
        }

        [Fact]
        public async Task GetNextValueAsync_TokenCancelledDuringRefill_CancelsOnlyThatCaller()
        {
            int calls = 0;
            TaskCompletionSource<int[]> refill = new();
            AsyncRefillEnumerator<int> enumerator = new(_ =>
            {
                calls++;
                return refill.Task;
            }, 1);
            using CancellationTokenSource cts = new();

            Task<int> refilling = enumerator.GetNextValueAsync().AsTask();
            Task<int> cancelled = enumerator.GetNextValueAsync(cts.Token).AsTask();
            await cts.CancelAsync();

            await FluentActions.Awaiting(() => cancelled).Should().ThrowAsync<OperationCanceledException>();
            refill.SetResult([42]);
            (await refilling).Should().Be(42);
            calls.Should().Be(1);
        }
    }
}
