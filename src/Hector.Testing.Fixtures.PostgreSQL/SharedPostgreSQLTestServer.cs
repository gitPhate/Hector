using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL
{
    /// <summary>
    /// One container per test assembly: derive a parameterless type and register it as an xUnit assembly fixture.
    /// Every lease is a database cloned from a template.
    /// </summary>
    public abstract class SharedPostgreSQLTestServer : ITestDatabaseProvider, IAsyncDisposable
    {
        private const string EmptyTemplate = "tpl_empty";
        private const string DumpTemplate = "tpl_dump";
        private const int MaxCloneAttempts = 3;

        private readonly PostgreSQLDatabaseOptions _options;
        private readonly PostgreSQLTestContainer _container;
        private readonly SemaphoreSlim _gate = new(1, 1);

        private bool _started;
        private bool _emptyTemplateBuilt;
        private bool _dumpTemplateBuilt;
        private int _databaseCounter;

        protected SharedPostgreSQLTestServer(PostgreSQLDatabaseOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            _options = options;
            _container = PostgreSQLProviderServices.NewContainer(options);
        }

        public async Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default)
        {
            string? dumpFilePath = useEmptyDatabase ? null : PostgreSQLProviderServices.RequireDumpFilePath(_options);
            string template = useEmptyDatabase ? EmptyTemplate : DumpTemplate;

            await EnsureTemplateAsync(template, dumpFilePath, cancellationToken).ConfigureAwait(false);

            string databaseName = $"test_{Interlocked.Increment(ref _databaseCounter)}";
            await CloneAsync(template, databaseName, cancellationToken).ConfigureAwait(false);

            return new TestDatabaseLease(_container.ConnectionStringFor(databaseName), () => ReleaseAsync(databaseName));
        }

        public void AddAsyncDao(IServiceCollection services, string connectionString) =>
            PostgreSQLProviderServices.AddAsyncDao(services, connectionString, _options);

        public Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            PostgreSQLFixtureRunner.ExecuteFileAsync(dao, filePath, cancellationToken);

        public async ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);

            if (_started)
            {
                _started = false;
                await _container.DisposeAsync().ConfigureAwait(false);
            }

            _gate.Dispose();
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
                    await _container.RestoreDatabaseDumpAsync(dumpFilePath, template, cancellationToken).ConfigureAwait(false);
                }

                if (_options.PrepareDatabaseAsync is not null)
                {
                    // Not pooled: no session may stay open on a template
                    await _options.PrepareDatabaseAsync(_container.ConnectionStringFor(template, pooling: false), cancellationToken).ConfigureAwait(false);
                }
            }
            catch
            {
                try
                {
                    await _container.DropDatabaseAsync(template, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best effort: the original exception is the one to report
                }

                throw;
            }
        }

        private async Task CloneAsync(string template, string databaseName, CancellationToken cancellationToken)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await _container.CloneDatabaseAsync(template, databaseName, cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.ObjectInUse && attempt < MaxCloneAttempts)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private async ValueTask ReleaseAsync(string databaseName)
        {
            await using (NpgsqlConnection connection = new(_container.ConnectionStringFor(databaseName)))
            {
                NpgsqlConnection.ClearPool(connection);
            }

            await _container.DropDatabaseAsync(databaseName).ConfigureAwait(false);
        }
    }
}
