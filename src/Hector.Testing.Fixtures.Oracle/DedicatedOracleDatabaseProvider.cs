using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle;

/// <summary>One container per fixture, disposed with it.</summary>
public sealed class DedicatedOracleDatabaseProvider : IFixtureOwnedDatabaseProvider
{
    private readonly OracleDatabaseOptions _options;
    private readonly OracleTestContainer _container;

    public DedicatedOracleDatabaseProvider(OracleDatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _container = OracleProviderServices.NewContainer(options);
    }

    public async Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default)
    {
        string? dumpFilePath = useEmptyDatabase ? null : OracleProviderServices.RequireDumpFilePath(_options);

        await _container.StartAsync(cancellationToken).ConfigureAwait(false);

        if (dumpFilePath is not null)
        {
            await _container
                .RestoreDatabaseDumpAsync(dumpFilePath, _options.ContainerDatabaseName, _options.DumpSchema, cancellationToken)
                .ConfigureAwait(false);
        }

        string connectionString = _container.ConnectionString;

        if (_options.PrepareDatabaseAsync is not null)
        {
            await _options.PrepareDatabaseAsync(connectionString, cancellationToken).ConfigureAwait(false);
        }

        return new TestDatabaseLease(connectionString, () => ValueTask.CompletedTask);
    }

    public void AddAsyncDao(IServiceCollection services, string connectionString) =>
        OracleProviderServices.AddAsyncDao(services, connectionString, _options);

    public Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
        OracleFixtureRunner.ExecuteFileAsync(dao, filePath, cancellationToken);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
