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
        [Fact]
        public async Task DoInParallelColletingResultsAsync_FuncReturnsResults_CollectsResultPerModel()
        {
            List<int> models = [1, 2, 3];

            Dictionary<int, int[]> results =
                await ParallelHelper
                    .DoInParallelColletingResultsAsync
                    (
                        models.ToArray(),
                        (a, b) =>
                        {
                            int[] r = [1, 2];
                            return Task.FromResult(r);
                        }
                    );

            results.Should().NotBeNullOrEmpty()
                .And.HaveCount(3)
                .And.AllSatisfy(x => x.Value.Should().NotBeNullOrEmpty().And.HaveCount(2));
        }

        [Fact]
        public async Task DoInParallelColletingResultsAsync_AsyncLambda_CollectsResultPerModel()
        {
            int[] models = [1, 2, 3];

            Dictionary<int, int[]> results =
                await ParallelHelper
                    .DoInParallelColletingResultsAsync
                    (
                        models,
                        async (a, ct) =>
                        {
                            await Task.Delay(10, ct);
                            return new[] { a, a * 2 };
                        }
                    );

            results.Should().HaveCount(3);
            results[2].Should().Equal(2, 4);
        }

        [Fact]
        public async Task DoInParallelColletingResultsAsync_ActionWithDictionary_CollectsResultPerModel()
        {
            int[] models = [1, 2, 3];

            Dictionary<int, int[]> results =
                await ParallelHelper
                    .DoInParallelColletingResultsAsync<int, int>
                    (
                        models,
                        (a, dict, ct) =>
                        {
                            dict.TryAdd(a, [a]);
                            return Task.CompletedTask;
                        }
                    );

            results.Should().HaveCount(3);
            results[3].Should().Equal(3);
        }

        [Fact]
        public async Task DoInParallelColletingResultsAsync_FuncThrows_PropagatesException()
        {
            int[] models = [1, 2, 3];

            Func<Task> act = () =>
                ParallelHelper.DoInParallelColletingResultsAsync<int, int>(
                    models,
                    (a, ct) => Task.FromException<int[]>(new InvalidOperationException("boom")));

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        }

        [Fact]
        public void DoInParallelColletingResultsAsync_NullArguments_ThrowsArgumentNullException()
        {
            Func<int, CancellationToken, Task<int[]>> func = (a, ct) => Task.FromResult(new[] { a });
            Func<int, ConcurrentDictionary<int, int[]>, CancellationToken, Task> action = (a, d, ct) => Task.CompletedTask;

            Action nullModels = () => _ = ParallelHelper.DoInParallelColletingResultsAsync(null!, func);
            Action nullFunc = () => _ = ParallelHelper.DoInParallelColletingResultsAsync<int, int>([1], (Func<int, CancellationToken, Task<int[]>>)null!);
            Action nullModelsAction = () => _ = ParallelHelper.DoInParallelColletingResultsAsync(null!, action);
            Action nullAction = () => _ = ParallelHelper.DoInParallelColletingResultsAsync<int, int>([1], (Func<int, ConcurrentDictionary<int, int[]>, CancellationToken, Task>)null!);

            nullModels.Should().Throw<ArgumentNullException>().WithParameterName("models");
            nullFunc.Should().Throw<ArgumentNullException>().WithParameterName("actionTask");
            nullModelsAction.Should().Throw<ArgumentNullException>().WithParameterName("models");
            nullAction.Should().Throw<ArgumentNullException>().WithParameterName("actionTask");
        }

        [Fact]
        public void ParallelHelper_Declaration_IsStaticClass()
        {
            typeof(ParallelHelper).IsAbstract.Should().BeTrue();
            typeof(ParallelHelper).IsSealed.Should().BeTrue();
        }
    }
}
