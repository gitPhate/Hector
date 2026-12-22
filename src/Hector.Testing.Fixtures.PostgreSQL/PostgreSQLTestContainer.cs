using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Npgsql;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Testcontainers.PostgreSql;

namespace Hector.Testing.Fixtures.PostgreSQL
{
    public sealed record PostgreSQLTestContainerOptions(string DatabaseName)
    {
        public string Image { get; init; } = "postgres:18-alpine";
        public string Username { get; init; } = "postgres";
        public string Password { get; init; } = "Test123!";

        /// <summary>Host port bound when a debugger is attached; a random one is used otherwise.</summary>
        public int? DebugPort { get; init; } = 65473;

        /// <summary>
        /// Host folder mounted read-only into the container: the dumps it holds are restored in place, whatever their size.
        /// </summary>
        public string? DumpFolder { get; init; }
    }

    public sealed class PostgreSQLTestContainer : IAsyncDisposable
    {
        private const string MaintenanceDatabase = "postgres";
        private const string MountedDumpFolder = "/dumps";

        private readonly PostgreSQLTestContainerOptions _options;
        private readonly PostgreSqlContainer _container;

        /// <summary>Targets <see cref="PostgreSQLTestContainerOptions.DatabaseName"/>.</summary>
        public string ConnectionString => ConnectionStringFor(_options.DatabaseName);

        public PostgreSQLTestContainer(PostgreSQLTestContainerOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            _options = options;

            PostgreSqlBuilder builder =
                new PostgreSqlBuilder(options.Image)
                    .WithDatabase(options.DatabaseName)
                    .WithUsername(options.Username)
                    .WithPassword(options.Password)
                    .WithCommand("-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off");

            if (Debugger.IsAttached && options.DebugPort is int debugPort)
            {
                builder = builder.WithPortBinding(debugPort, PostgreSqlBuilder.PostgreSqlPort);
            }

            if (options.DumpFolder is not null)
            {
                builder = builder.WithBindMount(Path.GetFullPath(options.DumpFolder), MountedDumpFolder, AccessMode.ReadOnly);
            }

            _container = builder.Build();
        }

        public Task StartAsync(CancellationToken cancellationToken = default) => _container.StartAsync(cancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();

        public string ConnectionStringFor(string databaseName, bool pooling = true) =>
            new NpgsqlConnectionStringBuilder
            {
                Host = _container.Hostname,
                Port = _container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort),
                Database = databaseName,
                Username = _options.Username,
                Password = _options.Password,
                Pooling = pooling,
                IncludeErrorDetail = true
            }.ConnectionString;

        public Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default) =>
            ExecuteMaintenanceAsync($"CREATE DATABASE {Quote(databaseName)}", cancellationToken);

        public Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken = default) =>
            ExecuteMaintenanceAsync($"DROP DATABASE IF EXISTS {Quote(databaseName)} WITH (FORCE)", cancellationToken);

        public async Task CloneDatabaseAsync(string templateDatabaseName, string targetDatabaseName, CancellationToken cancellationToken = default)
        {
            await using NpgsqlConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);

            await using (NpgsqlCommand terminate = connection.CreateCommand())
            {
                terminate.CommandText = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid()";
                terminate.Parameters.AddWithValue("name", templateDatabaseName);
                await terminate.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using NpgsqlCommand clone = connection.CreateCommand();
            clone.CommandText = $"CREATE DATABASE {Quote(targetDatabaseName)} TEMPLATE {Quote(templateDatabaseName)} STRATEGY = FILE_COPY";
            clone.CommandTimeout = 0;
            await clone.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Restores a <c>pg_restore</c>-compatible dump into an existing database.</summary>
        public async Task RestoreDatabaseDumpAsync(string dumpFilePath, string databaseName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(dumpFilePath);
            ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

            // A folder per restore: the copy keeps the file name, so concurrent restores would collide
            string containerFolder = $"/tmp/restore-{Guid.NewGuid():N}";
            string containerPath = $"{containerFolder}/{Path.GetFileName(dumpFilePath)}";

            try
            {
                if (DumpFile.MountedPath(dumpFilePath, _options.DumpFolder, MountedDumpFolder) is { } mountedPath)
                {
                    // pg_restore seeks through the dump, several times slower on a mounted folder than on a local copy
                    await ExecAsync(["mkdir", "-p", containerFolder], cancellationToken).ConfigureAwait(false);
                    await ExecAsync(["cp", mountedPath, containerPath], cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _container.CopyAsync(DumpFile.ForCopy(dumpFilePath), containerFolder, ct: cancellationToken).ConfigureAwait(false);
                }

                await ExecAsync
                (
                    [
                        "pg_restore", "--no-owner", "--no-privileges", "--disable-triggers",
                        "--username", _options.Username,
                        "--dbname", databaseName,
                        containerPath
                    ],
                    cancellationToken
                )
                .ConfigureAwait(false);
            }
            finally
            {
                await _container.ExecAsync(["rm", "-rf", containerFolder], CancellationToken.None).ConfigureAwait(false);
            }
        }

        // For the restore tests only: it produces the dump they restore
        internal async Task BackupDatabaseAsync(string databaseName, string dumpFilePath, CancellationToken cancellationToken = default)
        {
            string containerPath = $"/tmp/backup-{Guid.NewGuid():N}.dump";

            await ExecAsync(["pg_dump", "-Fc", "--username", _options.Username, "--file", containerPath, databaseName], cancellationToken).ConfigureAwait(false);

            byte[] dump = await _container.ReadFileAsync(containerPath, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(dumpFilePath, dump, cancellationToken).ConfigureAwait(false);
        }

        private async Task ExecAsync(string[] command, CancellationToken cancellationToken)
        {
            ExecResult result = await _container.ExecAsync(command, cancellationToken).ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"{command[0]} failed with exit code {result.ExitCode}: {result.Stderr}");
            }
        }

        private async Task<NpgsqlConnection> OpenMaintenanceConnectionAsync(CancellationToken cancellationToken)
        {
            NpgsqlConnection connection = new(ConnectionStringFor(MaintenanceDatabase, pooling: false));
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            return connection;
        }

        private async Task ExecuteMaintenanceAsync(string sql, CancellationToken cancellationToken)
        {
            await using NpgsqlConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);
            await using NpgsqlCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";
    }
}
