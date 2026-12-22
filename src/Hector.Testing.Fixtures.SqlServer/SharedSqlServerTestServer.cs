using Hector.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer
{
    /// <summary>
    /// One container per test assembly: derive a parameterless type and register it as an xUnit assembly fixture.
    /// Every lease is a database restored from a template backup.
    /// </summary>
    public abstract class SharedSqlServerTestServer : ITestDatabaseProvider, IAsyncDisposable
    {
        private const string EmptyTemplate = "tpl_empty";
        private const string DumpTemplate = "tpl_dump";

        private readonly SqlServerDatabaseOptions _options;
        private readonly SqlServerTestContainer _container;
        private readonly SemaphoreSlim _gate = new(1, 1);

        private bool _started;
        private bool _emptyTemplateBuilt;
        private bool _dumpTemplateBuilt;
        private int _databaseCounter;

        protected SharedSqlServerTestServer(SqlServerDatabaseOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            _options = options;
            _container = SqlServerProviderServices.NewContainer(options);
        }

        public async Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default)
        {
            string? dumpFilePath = useEmptyDatabase ? null : SqlServerProviderServices.RequireDumpFilePath(_options);
            string template = useEmptyDatabase ? EmptyTemplate : DumpTemplate;

            await EnsureTemplateAsync(template, dumpFilePath, cancellationToken).ConfigureAwait(false);

            string databaseName = $"test_{Interlocked.Increment(ref _databaseCounter)}";
            await _container.RestoreFromContainerFileAsync(BackupPath(template), databaseName, cancellationToken).ConfigureAwait(false);

            return new TestDatabaseLease(_container.ConnectionStringFor(databaseName), () => ReleaseAsync(databaseName));
        }

        public void AddAsyncDao(IServiceCollection services, string connectionString) =>
            SqlServerProviderServices.AddAsyncDao(services, connectionString, _options);

        public Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            SqlServerFixtureRunner.ExecuteFileAsync(dao, filePath, cancellationToken);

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

        private static string BackupPath(string template) => $"/var/opt/mssql/backup/{template}.bak";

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
                if (dumpFilePath is null)
                {
                    await _container.CreateDatabaseAsync(template, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _container.RestoreDatabaseDumpAsync(dumpFilePath, template, cancellationToken).ConfigureAwait(false);
                }

                if (_options.PrepareDatabaseAsync is not null)
                {
                    await _options.PrepareDatabaseAsync(_container.ConnectionStringFor(template, pooling: false), cancellationToken).ConfigureAwait(false);
                }

                await _container.BackupToContainerFileAsync(template, BackupPath(template), cancellationToken).ConfigureAwait(false);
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

        private async ValueTask ReleaseAsync(string databaseName)
        {
            await using (SqlConnection connection = new(_container.ConnectionStringFor(databaseName)))
            {
                SqlConnection.ClearPool(connection);
            }

            await _container.DropDatabaseAsync(databaseName).ConfigureAwait(false);
        }
    }
}
