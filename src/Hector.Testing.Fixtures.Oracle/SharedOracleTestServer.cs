using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle;

/// <summary>
/// One container per test assembly: derive a parameterless type and register it as an xUnit assembly fixture.
/// Every lease is a pluggable database cloned from a template. At most 13 are leased at once: further acquisitions
/// wait for a release.
/// </summary>
public abstract class SharedOracleTestServer : ITestDatabaseProvider, IAsyncDisposable
{
    private const string EmptyTemplate = "tpl_empty";
    private const string DumpTemplate = "tpl_dump";

    // The 16 databases of Oracle Free, minus the image's FREEPDB1 and the two templates
    private const int MaxLeases = 13;

    private readonly OracleDatabaseOptions _options;
    private readonly OracleTestContainer _container;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _places = new(MaxLeases, MaxLeases);

    private bool _started;
    private bool _containerDatabaseDropped;
    private bool _emptyTemplateBuilt;
    private bool _dumpTemplateBuilt;
    private int _databaseCounter;

    protected SharedOracleTestServer(OracleDatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _container = OracleProviderServices.NewContainer(options);
    }

    public async Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default)
    {
        string? dumpFilePath = useEmptyDatabase ? null : OracleProviderServices.RequireDumpFilePath(_options);
        string template = useEmptyDatabase ? EmptyTemplate : DumpTemplate;

        await EnsureTemplateAsync(template, dumpFilePath, cancellationToken).ConfigureAwait(false);
        await _places.WaitAsync(cancellationToken).ConfigureAwait(false);

        string databaseName = $"test_{Interlocked.Increment(ref _databaseCounter)}";

        try
        {
            await _container.CloneDatabaseAsync(template, databaseName, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await TryDropDatabaseAsync(databaseName).ConfigureAwait(false);
            _places.Release();
            throw;
        }

        int released = 0;

        return new TestDatabaseLease
        (
            _container.ConnectionStringFor(databaseName),
            // A second disposal must not give back a second place
            () => Interlocked.Exchange(ref released, 1) == 0 ? ReleaseAsync(databaseName) : ValueTask.CompletedTask
        );
    }

    public void AddAsyncDao(IServiceCollection services, string connectionString) =>
        OracleProviderServices.AddAsyncDao(services, connectionString, _options);

    public Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
        OracleFixtureRunner.ExecuteFileAsync(dao, filePath, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);

        if (_started)
        {
            _started = false;
            await _container.DisposeAsync().ConfigureAwait(false);
        }

        _gate.Dispose();
        _places.Dispose();
    }

    private async Task EnsureTemplateAsync(string template, string? dumpFilePath, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (!_started)
            {
                await _container.StartAsync(cancellationToken).ConfigureAwait(false);
                _started = true;
            }

            // Never leased here, and it would take one of the places
            if (!_containerDatabaseDropped)
            {
                await _container.DropDatabaseAsync(_options.ContainerDatabaseName, cancellationToken).ConfigureAwait(false);
                _containerDatabaseDropped = true;
            }

            bool isDumpTemplate = dumpFilePath is not null;

            if (isDumpTemplate ? _dumpTemplateBuilt : _emptyTemplateBuilt)
            {
                return;
            }

            await BuildTemplateAsync(template, dumpFilePath, cancellationToken).ConfigureAwait(false);

            if (isDumpTemplate)
            {
                _dumpTemplateBuilt = true;
            }
            else
            {
                _emptyTemplateBuilt = true;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task BuildTemplateAsync(string template, string? dumpFilePath, CancellationToken cancellationToken)
    {
        // Left over when dropping a half-built template failed
        await _container.DropDatabaseAsync(template, cancellationToken).ConfigureAwait(false);

        try
        {
            await _container.CreateDatabaseAsync(template, cancellationToken).ConfigureAwait(false);

            if (dumpFilePath is not null)
            {
                await _container.RestoreDatabaseDumpAsync(dumpFilePath, template, _options.DumpSchema, cancellationToken).ConfigureAwait(false);
            }

            if (_options.PrepareDatabaseAsync is not null)
            {
                await _options.PrepareDatabaseAsync(_container.ConnectionStringFor(template, pooling: false), cancellationToken).ConfigureAwait(false);
            }

            await _container.OpenReadOnlyAsync(template, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await TryDropDatabaseAsync(template).ConfigureAwait(false);
            throw;
        }
    }

    private async Task TryDropDatabaseAsync(string databaseName)
    {
        try
        {
            await _container.DropDatabaseAsync(databaseName, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Best effort: the original exception is the one to report
        }
    }

    private async ValueTask ReleaseAsync(string databaseName)
    {
        try
        {
            await using (OracleConnection connection = new(_container.ConnectionStringFor(databaseName)))
            {
                OracleConnection.ClearPool(connection);
            }

            await _container.DropDatabaseAsync(databaseName).ConfigureAwait(false);
        }
        finally
        {
            _places.Release();
        }
    }
}
