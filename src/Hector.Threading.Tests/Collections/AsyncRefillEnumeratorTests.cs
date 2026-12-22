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
            AsyncRefillEnumerator<int> enumerator = new(_ => Array.Empty<int>().AsResultTask(), 5);

            Func<Task> act = async () => await enumerator.GetNextValueAsync();

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("Unable to generate more values");
        }

        [Fact]
        public async Task GetNextValueAsync_FactoryThrows_PropagatesException()
        {
            AsyncRefillEnumerator<int> enumerator = new(_ => throw new ApplicationException("boom"), 5);

            Func<Task> act = async () => await enumerator.GetNextValueAsync();

            await act.Should().ThrowAsync<ApplicationException>().WithMessage("boom");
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

            Task<int> cancelled = enumerator.GetNextValueAsync(cts.Token).AsTask();
            Task<int> waiting = enumerator.GetNextValueAsync().AsTask();
            await cts.CancelAsync();

            await FluentActions.Awaiting(() => cancelled).Should().ThrowAsync<OperationCanceledException>();
            refill.SetResult([42]);
            (await waiting).Should().Be(42);
            calls.Should().Be(1);
        }

        [Fact]
        public async Task GetNextValueAsync_TokenCancelledBeforeNextRefill_DoesNotCallFactoryAgain()
        {
            int calls = 0;
            using CancellationTokenSource cts = new();
            AsyncRefillEnumerator<int> enumerator = new(_ =>
            {
                calls++;
                cts.Cancel();
                return Array.Empty<int>().AsResultTask();
            }, 1);

            Func<Task> act = async () => await enumerator.GetNextValueAsync(cts.Token);

            await act.Should().ThrowAsync<OperationCanceledException>();
            calls.Should().Be(1);
        }
    }
}
