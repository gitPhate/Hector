using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Testcontainers.MsSql;

namespace Hector.Testing.Fixtures.SqlServer
{
    public sealed record SqlServerTestContainerOptions(string DatabaseName)
    {
        public string Image { get; init; } = "mcr.microsoft.com/mssql/server:2022-latest";
        public string Password { get; init; } = "Test123!";

        /// <summary>Host port bound when a debugger is attached; a random one is used otherwise.</summary>
        public int? DebugPort { get; init; } = 61433;

        /// <summary>
        /// Host folder mounted read-only into the container: the dumps it holds are restored in place, whatever their size.
        /// </summary>
        public string? DumpFolder { get; init; }
    }

    public sealed class SqlServerTestContainer : IAsyncDisposable
    {
        private const string MaintenanceDatabase = "master";
        private const string DataFolder = "/var/opt/mssql/data";
        private const string BackupFolder = "/var/opt/mssql/backup";
        private const string MountedDumpFolder = "/var/opt/mssql/dumps";

        private readonly SqlServerTestContainerOptions _options;
        private readonly MsSqlContainer _container;

        /// <summary>Targets <see cref="SqlServerTestContainerOptions.DatabaseName"/>.</summary>
        public string ConnectionString => ConnectionStringFor(_options.DatabaseName);

        public SqlServerTestContainer(SqlServerTestContainerOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            _options = options;

            MsSqlBuilder builder =
                new MsSqlBuilder(options.Image)
                    .WithDatabase(options.DatabaseName)
                    .WithPassword(options.Password);

            if (Debugger.IsAttached && options.DebugPort is int debugPort)
            {
                builder = builder.WithPortBinding(debugPort, MsSqlBuilder.MsSqlPort);
            }

            if (options.DumpFolder is not null)
            {
                builder = builder.WithBindMount(Path.GetFullPath(options.DumpFolder), MountedDumpFolder, AccessMode.ReadOnly);
            }

            _container = builder.Build();
        }

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            await _container.StartAsync(cancellationToken).ConfigureAwait(false);

            // Created by the server user, which has to write its backups there
            await ExecAsync(["mkdir", "-p", BackupFolder], cancellationToken).ConfigureAwait(false);
        }

        public ValueTask DisposeAsync() => _container.DisposeAsync();

        public string ConnectionStringFor(string databaseName, bool pooling = true) =>
            new SqlConnectionStringBuilder
            {
                DataSource = $"{_container.Hostname},{_container.GetMappedPublicPort(MsSqlBuilder.MsSqlPort)}",
                InitialCatalog = databaseName,
                UserID = MsSqlBuilder.DefaultUsername,
                Password = _options.Password,
                Pooling = pooling,
                Encrypt = false,
                TrustServerCertificate = true
            }.ConnectionString;

        public Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default) =>
            ExecuteMaintenanceAsync($"CREATE DATABASE {Quote(databaseName)}", cancellationToken);

        public Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken = default) =>
            ExecuteMaintenanceAsync
            (
                $"IF DB_ID({Literal(databaseName)}) IS NOT NULL BEGIN " +
                $"ALTER DATABASE {Quote(databaseName)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                $"DROP DATABASE {Quote(databaseName)}; END",
                cancellationToken
            );

        public async Task CloneDatabaseAsync(string sourceDatabaseName, string targetDatabaseName, CancellationToken cancellationToken = default)
        {
            string backupPath = $"{BackupFolder}/{targetDatabaseName}.bak";

            try
            {
                await BackupToContainerFileAsync(sourceDatabaseName, backupPath, cancellationToken).ConfigureAwait(false);
                await RestoreFromContainerFileAsync(backupPath, targetDatabaseName, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await DeleteContainerFileAsync(backupPath).ConfigureAwait(false);
            }
        }

        /// <summary>Restores a <c>.bak</c> file as <paramref name="databaseName"/>, replacing it when it exists.</summary>
        public async Task RestoreDatabaseDumpAsync(string bakFilePath, string databaseName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bakFilePath);
            ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

            string backupPath = $"{BackupFolder}/test-database.bak";

            if (DumpFile.MountedPath(bakFilePath, _options.DumpFolder, MountedDumpFolder) is { } mountedPath)
            {
                await ExecAsync(["cp", "-f", mountedPath, backupPath], cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await CopyIntoContainerAsync(DumpFile.ForCopy(bakFilePath), backupPath, cancellationToken).ConfigureAwait(false);
            }

            await RestoreFromContainerFileAsync(backupPath, databaseName, cancellationToken).ConfigureAwait(false);
        }

        // For the restore tests only: it produces the backup they restore
        internal async Task BackupDatabaseAsync(string databaseName, string bakFilePath, CancellationToken cancellationToken = default)
        {
            string containerPath = $"{BackupFolder}/backup-{Guid.NewGuid():N}.bak";

            await BackupToContainerFileAsync(databaseName, containerPath, cancellationToken).ConfigureAwait(false);

            byte[] backup = await _container.ReadFileAsync(containerPath, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(bakFilePath, backup, cancellationToken).ConfigureAwait(false);
        }

        internal Task BackupToContainerFileAsync(string databaseName, string containerPath, CancellationToken cancellationToken) =>
            ExecuteMaintenanceAsync
            (
                $"BACKUP DATABASE {Quote(databaseName)} TO DISK = {Literal(containerPath)} WITH COPY_ONLY, INIT, CHECKSUM",
                cancellationToken
            );

        internal async Task RestoreFromContainerFileAsync(string containerPath, string databaseName, CancellationToken cancellationToken)
        {
            (string LogicalName, string Type)[] files = await ReadBackupFilesAsync(containerPath, cancellationToken).ConfigureAwait(false);

            if (files.Length == 0)
            {
                throw new InvalidOperationException($"The backup {containerPath} holds no files.");
            }

            var moves =
                files.Select((file, i) =>
                {
                    string extension = file.Type == "L" ? "ldf" : i == 0 ? "mdf" : "ndf";
                    return $"MOVE {Literal(file.LogicalName)} TO {Literal($"{DataFolder}/{databaseName}_{i}.{extension}")}";
                });

            await DropDatabaseAsync(databaseName, cancellationToken).ConfigureAwait(false);
            await ExecuteMaintenanceAsync
            (
                $"RESTORE DATABASE {Quote(databaseName)} FROM DISK = {Literal(containerPath)} WITH {string.Join(", ", moves)}, REPLACE, RECOVERY",
                cancellationToken
            )
            .ConfigureAwait(false);
        }

        internal Task DeleteContainerFileAsync(string containerPath) => ExecAsync(["rm", "-f", containerPath], CancellationToken.None);

        private async Task<(string LogicalName, string Type)[]> ReadBackupFilesAsync(string containerPath, CancellationToken cancellationToken)
        {
            await using SqlConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);
            await using SqlCommand command = connection.CreateCommand();
            command.CommandText = $"RESTORE FILELISTONLY FROM DISK = {Literal(containerPath)}";
            command.CommandTimeout = 0;

            await using SqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            List<(string LogicalName, string Type)> files = [];

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                files.Add((reader.GetString(reader.GetOrdinal("LogicalName")), reader.GetString(reader.GetOrdinal("Type"))));
            }

            return files.ToArray();
        }

        private async Task CopyIntoContainerAsync(FileInfo file, string containerPath, CancellationToken cancellationToken)
        {
            // The copy keeps the file name: go through a folder per restore, then give the file its expected one
            string copyFolder = $"{BackupFolder}/copy-{Guid.NewGuid():N}";

            // Created first by the server user: a folder made by the copy belongs to root, and nothing could be moved out of it
            await ExecAsync(["mkdir", "-p", copyFolder], cancellationToken).ConfigureAwait(false);

            try
            {
                await _container.CopyAsync(file, copyFolder, ct: cancellationToken).ConfigureAwait(false);
                await ExecAsync(["mv", "-f", $"{copyFolder}/{file.Name}", containerPath], cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await ExecAsync(["rm", "-rf", copyFolder], CancellationToken.None).ConfigureAwait(false);
            }
        }

        private async Task ExecAsync(string[] command, CancellationToken cancellationToken)
        {
            ExecResult result = await _container.ExecAsync(command, cancellationToken).ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"{command[0]} failed with exit code {result.ExitCode}: {result.Stderr}");
            }
        }

        private async Task<SqlConnection> OpenMaintenanceConnectionAsync(CancellationToken cancellationToken)
        {
            SqlConnection connection = new(ConnectionStringFor(MaintenanceDatabase, pooling: false));
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            return connection;
        }

        private async Task ExecuteMaintenanceAsync(string sql, CancellationToken cancellationToken)
        {
            await using SqlConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);
            await using SqlCommand command = connection.CreateCommand();
            command.CommandText = sql;
            // Backups and restores of large databases outlast the default timeout
            command.CommandTimeout = 0;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static string Quote(string identifier) => $"[{identifier.Replace("]", "]]")}]";

        private static string Literal(string value) => $"N'{value.Replace("'", "''")}'";
    }
}
