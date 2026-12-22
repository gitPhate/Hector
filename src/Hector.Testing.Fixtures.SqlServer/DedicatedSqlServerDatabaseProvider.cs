using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer
{
    /// <summary>One container per fixture, disposed with it.</summary>
    public sealed class DedicatedSqlServerDatabaseProvider : IFixtureOwnedDatabaseProvider
    {
        private readonly SqlServerDatabaseOptions _options;
        private readonly SqlServerTestContainer _container;

        public DedicatedSqlServerDatabaseProvider(SqlServerDatabaseOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            _options = options;
            _container = SqlServerProviderServices.NewContainer(options);
        }

        public async Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default)
        {
            string? dumpFilePath = useEmptyDatabase ? null : SqlServerProviderServices.RequireDumpFilePath(_options);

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
            SqlServerProviderServices.AddAsyncDao(services, connectionString, _options);

        public Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            SqlServerFixtureRunner.ExecuteFileAsync(dao, filePath, cancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}
