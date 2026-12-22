using System;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures
{
    /// <summary>A database handed out by a provider. Disposing the lease returns it.</summary>
    public sealed class TestDatabaseLease(string connectionString, Func<ValueTask> releaseAsync) : IAsyncDisposable
    {
        public string ConnectionString { get; } = connectionString;

        public ValueTask DisposeAsync() => releaseAsync();
    }
}
