using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures
{
    public interface ITestDatabaseProvider
    {
        /// <summary>
        /// Hands out a prepared database: an empty one when <paramref name="useEmptyDatabase"/> is true,
        /// otherwise one restored from the configured dump.
        /// </summary>
        Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default);

        /// <summary>Registers the provider's Hector.Data services against <paramref name="connectionString"/>.</summary>
        void AddAsyncDao(IServiceCollection services, string connectionString);

        Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default);
    }

    /// <summary>A provider whose lifetime is the fixture's: the fixture disposes it.</summary>
    public interface IFixtureOwnedDatabaseProvider : ITestDatabaseProvider, IAsyncDisposable;
}
