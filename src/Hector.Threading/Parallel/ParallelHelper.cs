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

            return DoInParallelCollectingResultsCoreAsync(models, actionTask, degreeOfParallelism);
        }

        private static async Task<Dictionary<TKey, TResult[]>> DoInParallelCollectingResultsCoreAsync<TKey, TResult>(TKey[] models, Func<TKey, ConcurrentDictionary<TKey, TResult[]>, CancellationToken, Task> actionTask, int degreeOfParallelism)
            where TKey : notnull
        {
            ConcurrentDictionary<TKey, TResult[]> resultDataDict = new(degreeOfParallelism, models.Length);

            await ForEachAsyncHelper
                .Parallel_ForEachAsync
                (
                    models,
                    new ParallelOptions { MaxDegreeOfParallelism = degreeOfParallelism },
                    (x, c) => actionTask(x, resultDataDict, c)
                )
                .ConfigureAwait(false);

            return resultDataDict.ToDictionary(x => x.Key, x => x.Value);
        }
    }
}
