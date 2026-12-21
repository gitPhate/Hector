using System;
using System.Threading.Tasks;

namespace Hector.Threading
{
    public sealed class AsyncLazy<T>(Func<Task<T>> factory)
    {
        private readonly Lazy<Task<T>> _instance = new(factory);

        public Task<T> Value => _instance.Value;
    }

    public sealed class AsyncLazy(Func<Task> factory)
    {
        private readonly Lazy<Task> _instance = new(factory);

        public Task Value => _instance.Value;
    }
}
