using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Threading
{
    /// <summary>Runs an asynchronous factory on the first access to <see cref="Value"/> and shares its task.</summary>
    /// <param name="factory">The operation to run.</param>
    /// <param name="mode">
    /// Thread safety of the initialization, see <see cref="LazyThreadSafetyMode"/>. With
    /// <see cref="LazyThreadSafetyMode.PublicationOnly"/> concurrent first accesses can each run the factory, and
    /// an exception thrown before the factory returns its task is not cached.
    /// </param>
    public sealed class AsyncLazy<T>(Func<Task<T>> factory, LazyThreadSafetyMode mode = LazyThreadSafetyMode.ExecutionAndPublication)
    {
        private readonly Lazy<Task<T>> _instance = new(factory, mode);

        public Task<T> Value => _instance.Value;
    }

    /// <inheritdoc cref="AsyncLazy{T}"/>
    public sealed class AsyncLazy(Func<Task> factory, LazyThreadSafetyMode mode = LazyThreadSafetyMode.ExecutionAndPublication)
    {
        private readonly Lazy<Task> _instance = new(factory, mode);

        public Task Value => _instance.Value;
    }
}
