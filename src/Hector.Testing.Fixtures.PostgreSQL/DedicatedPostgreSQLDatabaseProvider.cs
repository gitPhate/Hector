using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL
{
    /// <summary>One container per fixture, disposed with it.</summary>
    public sealed class DedicatedPostgreSQLDatabaseProvider : IFixtureOwnedDatabaseProvider
    {
        private readonly PostgreSQLDatabaseOptions _options;
        private readonly PostgreSQLTestContainer _container;

        public DedicatedPostgreSQLDatabaseProvider(PostgreSQLDatabaseOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            _options = options;
            _container = PostgreSQLProviderServices.NewContainer(options);
        }

        public async Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default)
        {
            string? dumpFilePath = useEmptyDatabase ? null : PostgreSQLProviderServices.RequireDumpFilePath(_options);

            await _container.StartAsync(cancellationToken).ConfigureAwait(false);

            if (dumpFilePath is not null)
            {
                await _container.RestoreDatabaseDumpAsync(dumpFilePath, _options.ContainerDatabaseName, cancellationToken).ConfigureAwait(false);
            }

            string connectionString = _container.ConnectionString;

            if (_options.PrepareDatabaseAsync is not null)
            {
                await _options.PrepareDatabaseAsync(connectionString, cancellationToken).ConfigureAwait(false);
            }

            return new TestDatabaseLease(connectionString, () => ValueTask.CompletedTask);
        }

        public void AddAsyncDao(IServiceCollection services, string connectionString) =>
            PostgreSQLProviderServices.AddAsyncDao(services, connectionString, _options);

        public Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            PostgreSQLFixtureRunner.ExecuteFileAsync(dao, filePath, cancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}
