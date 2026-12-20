using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading.Parallel
{
    internal static class ForEachAsyncHelper
    {
        internal static Task Parallel_ForEachAsync<TSource>(IEnumerable<TSource> source, ParallelOptions parallelOptions, Func<TSource, CancellationToken, Task> body)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (parallelOptions == null) throw new ArgumentNullException(nameof(parallelOptions));
            if (body == null) throw new ArgumentNullException(nameof(body));

            return System.Threading.Tasks.Parallel.ForEachAsync(source, parallelOptions, (item, ct) => new ValueTask(body(item, ct)));
        }
    }
}
