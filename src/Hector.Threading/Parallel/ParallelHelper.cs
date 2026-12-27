using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading.Parallel
{
    public static class ParallelHelper
    {
        public static Task<Dictionary<TKey, TResult[]>> DoInParallelCollectingResultsAsync<TKey, TResult>(TKey[] models, Func<TKey, CancellationToken, Task<TResult[]>> actionTask, int degreeOfParallelism = 5)
            where TKey : notnull
        {
            if (models == null) throw new ArgumentNullException(nameof(models));
            if (actionTask == null) throw new ArgumentNullException(nameof(actionTask));
            ValidateDegreeOfParallelism(degreeOfParallelism);

            Func<TKey, ConcurrentDictionary<TKey, TResult[]>, CancellationToken, Task> action =
                async (x, y, z) =>
                {
                    TResult[] res = await actionTask(x, z).ConfigureAwait(false);
                    y.TryAdd(x, res);
                };

            return DoInParallelCollectingResultsAsync(models, action, degreeOfParallelism);
        }

        public static Task<Dictionary<TKey, TResult[]>> DoInParallelCollectingResultsAsync<TKey, TResult>(TKey[] models, Func<TKey, ConcurrentDictionary<TKey, TResult[]>, CancellationToken, Task> actionTask, int degreeOfParallelism = 5)
            where TKey : notnull
        {
            if (models == null) throw new ArgumentNullException(nameof(models));
            if (actionTask == null) throw new ArgumentNullException(nameof(actionTask));
            ValidateDegreeOfParallelism(degreeOfParallelism);

            return DoInParallelCollectingResultsCoreAsync(models, actionTask, degreeOfParallelism);
        }

        // -1 means unlimited.
        private static void ValidateDegreeOfParallelism(int degreeOfParallelism)
        {
            if (degreeOfParallelism == 0 || degreeOfParallelism < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(degreeOfParallelism), degreeOfParallelism, "The degree of parallelism must be positive, or -1 for unlimited.");
            }
        }

        private static async Task<Dictionary<TKey, TResult[]>> DoInParallelCollectingResultsCoreAsync<TKey, TResult>(TKey[] models, Func<TKey, ConcurrentDictionary<TKey, TResult[]>, CancellationToken, Task> actionTask, int degreeOfParallelism)
            where TKey : notnull
        {
            ConcurrentDictionary<TKey, TResult[]> resultDataDict = new();

            // Parallel.ForEachAsync reads -1 as Environment.ProcessorCount, not as unlimited.
            int maxDegreeOfParallelism = degreeOfParallelism == -1 ? int.MaxValue : degreeOfParallelism;

            await System.Threading.Tasks.Parallel
                .ForEachAsync
                (
                    models.Distinct(),
                    new ParallelOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism },
                    (x, c) => new ValueTask(actionTask(x, resultDataDict, c))
                )
                .ConfigureAwait(false);

            return resultDataDict.ToDictionary(x => x.Key, x => x.Value);
        }
    }
}
