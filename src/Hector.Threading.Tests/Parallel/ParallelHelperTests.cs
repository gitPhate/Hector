using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Threading.Parallel;

namespace Hector.Threading.Tests.Parallel
{
    public class ParallelHelperTests
    {
        private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_FuncOverload_MapsEachModelToItsOwnResult()
        {
            int[] models = [1, 2, 3];

            Dictionary<int, int[]> results =
                await ParallelHelper.DoInParallelCollectingResultsAsync(
                    models,
                    async (a, ct) =>
                    {
                        await Task.Yield();
                        return new[] { a, a * 2 };
                    });

            results.Should().BeEquivalentTo(new Dictionary<int, int[]>
            {
                [1] = [1, 2],
                [2] = [2, 4],
                [3] = [3, 6],
            });
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_FuncOverloadWithNoModels_ReturnsEmptyDictionary()
        {
            Dictionary<int, int[]> results =
                await ParallelHelper.DoInParallelCollectingResultsAsync<int, int>([], (a, ct) => Task.FromResult(new[] { a }));

            results.Should().BeEmpty();
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_FuncThrows_PropagatesException()
        {
            int[] models = [1, 2, 3];

            Func<Task> act = () =>
                ParallelHelper.DoInParallelCollectingResultsAsync<int, int>(
                    models,
                    (a, ct) => Task.FromException<int[]>(new InvalidOperationException("boom")));

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_DictionaryOverload_ReturnsWhatTheActionWrote()
        {
            int[] models = [1, 2, 3];

            Dictionary<int, int[]> results =
                await ParallelHelper.DoInParallelCollectingResultsAsync<int, int>(
                    models,
                    (a, dict, ct) =>
                    {
                        dict.TryAdd(a, [a, a * 10]);
                        return Task.CompletedTask;
                    });

            results.Should().BeEquivalentTo(new Dictionary<int, int[]>
            {
                [1] = [1, 10],
                [2] = [2, 20],
                [3] = [3, 30],
            });
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_DegreeOfParallelismIsThree_NeverRunsMoreThanThreeBodiesAtOnce()
        {
            int[] models = Enumerable.Range(1, 20).ToArray();
            int current = 0;
            int peak = 0;
            TaskCompletionSource reachedThree = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

            Task<Dictionary<int, int[]>> run = ParallelHelper.DoInParallelCollectingResultsAsync(
                models,
                async (a, ct) =>
                {
                    int now = Interlocked.Increment(ref current);
                    int seen;
                    while (now > (seen = Volatile.Read(ref peak)))
                    {
                        Interlocked.CompareExchange(ref peak, now, seen);
                    }

                    if (now == 3)
                    {
                        reachedThree.TrySetResult();
                    }

                    await gate.Task;
                    Interlocked.Decrement(ref current);
                    return new[] { a };
                },
                degreeOfParallelism: 3);
            await reachedThree.Task.WaitAsync(TestTimeout);
            gate.SetResult();
            Dictionary<int, int[]> results = await run.WaitAsync(TestTimeout);

            peak.Should().Be(3);
            results.Should().HaveCount(20);
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_UnlimitedDegreeOfParallelism_ProcessesEveryModel()
        {
            int[] models = Enumerable.Range(1, 50).ToArray();

            Dictionary<int, int[]> results =
                await ParallelHelper.DoInParallelCollectingResultsAsync(
                    models,
                    (a, ct) => Task.FromResult(new[] { a }),
                    degreeOfParallelism: -1);

            results.Keys.Should().BeEquivalentTo(models);
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_FuncOverloadWithUnlimitedDegreeOfParallelism_RunsMoreBodiesAtOnceThanProcessors()
        {
            int[] models = Enumerable.Range(1, Environment.ProcessorCount * 4).ToArray();
            int started = 0;
            TaskCompletionSource allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

            Task<Dictionary<int, int[]>> run = ParallelHelper.DoInParallelCollectingResultsAsync(
                models,
                async (a, ct) =>
                {
                    if (Interlocked.Increment(ref started) == models.Length)
                    {
                        allStarted.TrySetResult();
                    }

                    await gate.Task;
                    return new[] { a };
                },
                degreeOfParallelism: -1);
            await allStarted.Task.WaitAsync(TestTimeout);
            gate.SetResult();
            Dictionary<int, int[]> results = await run.WaitAsync(TestTimeout);

            results.Keys.Should().BeEquivalentTo(models);
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_DictionaryOverloadWithUnlimitedDegreeOfParallelism_RunsMoreBodiesAtOnceThanProcessors()
        {
            int[] models = Enumerable.Range(1, Environment.ProcessorCount * 4).ToArray();
            int started = 0;
            TaskCompletionSource allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

            Task<Dictionary<int, int[]>> run = ParallelHelper.DoInParallelCollectingResultsAsync<int, int>(
                models,
                async (a, dict, ct) =>
                {
                    if (Interlocked.Increment(ref started) == models.Length)
                    {
                        allStarted.TrySetResult();
                    }

                    await gate.Task;
                    dict.TryAdd(a, [a]);
                },
                degreeOfParallelism: -1);
            await allStarted.Task.WaitAsync(TestTimeout);
            gate.SetResult();
            Dictionary<int, int[]> results = await run.WaitAsync(TestTimeout);

            results.Keys.Should().BeEquivalentTo(models);
        }

        [Fact]
        public void DoInParallelCollectingResultsAsync_FuncOverloadWithNullModels_ThrowsArgumentNullException()
        {
            Func<int, CancellationToken, Task<int[]>> func = (a, ct) => Task.FromResult(new[] { a });

            Action act = () => _ = ParallelHelper.DoInParallelCollectingResultsAsync(null!, func);

            act.Should().Throw<ArgumentNullException>().WithParameterName("models");
        }

        [Fact]
        public void DoInParallelCollectingResultsAsync_FuncOverloadWithNullFunction_ThrowsArgumentNullException()
        {
            Action act = () => _ = ParallelHelper.DoInParallelCollectingResultsAsync<int, int>([1], (Func<int, CancellationToken, Task<int[]>>)null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("actionTask");
        }

        [Fact]
        public void DoInParallelCollectingResultsAsync_DictionaryOverloadWithNullModels_ThrowsArgumentNullException()
        {
            Func<int, ConcurrentDictionary<int, int[]>, CancellationToken, Task> action = (a, d, ct) => Task.CompletedTask;

            Action act = () => _ = ParallelHelper.DoInParallelCollectingResultsAsync(null!, action);

            act.Should().Throw<ArgumentNullException>().WithParameterName("models");
        }

        [Fact]
        public void DoInParallelCollectingResultsAsync_DictionaryOverloadWithNullAction_ThrowsArgumentNullException()
        {
            Action act = () => _ = ParallelHelper.DoInParallelCollectingResultsAsync<int, int>([1], (Func<int, ConcurrentDictionary<int, int[]>, CancellationToken, Task>)null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("actionTask");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-2)]
        public void DoInParallelCollectingResultsAsync_FuncOverloadWithInvalidDegreeOfParallelism_ThrowsSynchronouslyWithoutInvokingFunction(int degreeOfParallelism)
        {
            bool invoked = false;

            Action act = () => _ = ParallelHelper.DoInParallelCollectingResultsAsync(
                [1, 2],
                (a, ct) => { invoked = true; return Task.FromResult(new[] { a }); },
                degreeOfParallelism);

            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("degreeOfParallelism");
            invoked.Should().BeFalse();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-2)]
        public void DoInParallelCollectingResultsAsync_DictionaryOverloadWithInvalidDegreeOfParallelism_ThrowsSynchronouslyWithoutInvokingFunction(int degreeOfParallelism)
        {
            bool invoked = false;

            Action act = () => _ = ParallelHelper.DoInParallelCollectingResultsAsync<int, int>(
                [1, 2],
                (a, dict, ct) => { invoked = true; return Task.CompletedTask; },
                degreeOfParallelism);

            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("degreeOfParallelism");
            invoked.Should().BeFalse();
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_FuncOverloadWithDuplicateModels_InvokesFunctionOncePerDistinctModel()
        {
            ConcurrentBag<int> invokedWith = [];

            Dictionary<int, int[]> results =
                await ParallelHelper.DoInParallelCollectingResultsAsync(
                    [1, 1, 2],
                    (a, ct) =>
                    {
                        invokedWith.Add(a);
                        return Task.FromResult(new[] { a });
                    });

            invokedWith.Should().BeEquivalentTo([1, 2]);
            results.Keys.Should().BeEquivalentTo([1, 2]);
        }

        [Fact]
        public async Task DoInParallelCollectingResultsAsync_DictionaryOverloadWithDuplicateModels_InvokesActionOncePerDistinctModel()
        {
            ConcurrentBag<int> invokedWith = [];

            Dictionary<int, int[]> results =
                await ParallelHelper.DoInParallelCollectingResultsAsync<int, int>(
                    [1, 1, 2],
                    (a, dict, ct) =>
                    {
                        invokedWith.Add(a);
                        dict.TryAdd(a, [a]);
                        return Task.CompletedTask;
                    });

            invokedWith.Should().BeEquivalentTo([1, 2]);
            results.Keys.Should().BeEquivalentTo([1, 2]);
        }
    }
}
