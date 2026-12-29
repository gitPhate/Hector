using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Testcontainers.Oracle;

namespace Hector.Testing.Fixtures.Oracle;

/// <summary>A database is a pluggable database (PDB) of the container.</summary>
public sealed record OracleTestContainerOptions(string DatabaseName)
{
    public string Image { get; init; } = "gvenzl/oracle-free:23-slim-faststart";

    /// <summary>The user that owns the tables, created in every database.</summary>
    public string Username { get; init; } = "APP";

    /// <summary>Password of <see cref="Username"/>, <c>SYS</c> and <c>SYSTEM</c>.</summary>
    public string Password { get; init; } = "Test123!";

    /// <summary>Host port bound when a debugger is attached; a random one is used otherwise.</summary>
    public int? DebugPort { get; init; } = 61521;

    /// <summary>
    /// Host folder mounted read-only into the container: the dumps it holds are restored in place, whatever their size.
    /// </summary>
    public string? DumpFolder { get; init; }
}

public sealed partial class OracleTestContainer : IAsyncDisposable
{
    private const string RootService = "FREE";
    private const string DataFolder = "/opt/oracle/oradata/FREE";
    private const string MountedDumpFolder = "/opt/oracle/mounted-dumps";
    private const string WorkFolder = "/opt/oracle/dumps";
    private const string WorkDirectory = "HECTOR_DUMPS";
    private const string ReadOnly = "READ ONLY";
    private const string ReadWrite = "READ WRITE";
    private const string Mounted = "MOUNTED";

    private readonly OracleTestContainerOptions _options;
    private readonly OracleContainer _container;

    /// <summary>Targets <see cref="OracleTestContainerOptions.DatabaseName"/>.</summary>
    public string ConnectionString => ConnectionStringFor(_options.DatabaseName);

    public OracleTestContainer(OracleTestContainerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        RequireIdentifier(options.DatabaseName);
        RequireIdentifier(options.Username);
        _options = options;

        OracleBuilder builder =
            new OracleBuilder(options.Image)
                .WithDatabase(options.DatabaseName)
                .WithUsername(options.Username)
                .WithPassword(options.Password);

        if (Debugger.IsAttached && options.DebugPort is int debugPort)
        {
            builder = builder.WithPortBinding(debugPort, OracleBuilder.OraclePort);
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

        // Created by the server user, which has to write its dumps there
        await ExecAsync(["mkdir", "-p", WorkFolder], cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public string ConnectionStringFor(string databaseName, bool pooling = true) =>
        new OracleConnectionStringBuilder
        {
            DataSource = DataSource(databaseName),
            UserID = _options.Username,
            Password = _options.Password,
            Pooling = pooling
        }.ConnectionString;

    /// <summary>Creates an empty database holding the user <see cref="OracleTestContainerOptions.Username"/>.</summary>
    public async Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        RequireIdentifier(databaseName);
        await using OracleConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);

        await ExecuteAsync
        (
            connection,
            $"CREATE PLUGGABLE DATABASE {databaseName} " +
            $"ADMIN USER pdbadmin IDENTIFIED BY {QuotedPassword} " +
            $"FILE_NAME_CONVERT = ('pdbseed', '{databaseName}') " +
            $"DEFAULT TABLESPACE users DATAFILE '{DataFolder}/{databaseName}/users01.dbf' SIZE 1M AUTOEXTEND ON NEXT 10M MAXSIZE UNLIMITED",
            cancellationToken
        )
        .ConfigureAwait(false);

        await OpenDatabaseAsync(connection, databaseName, ReadWrite, cancellationToken).ConfigureAwait(false);

        await ExecuteAsync(connection, $"ALTER SESSION SET CONTAINER = {databaseName}", cancellationToken).ConfigureAwait(false);
        await ExecuteAsync
        (
            connection,
            $"CREATE USER {_options.Username} IDENTIFIED BY {QuotedPassword} DEFAULT TABLESPACE users QUOTA UNLIMITED ON users",
            cancellationToken
        )
        .ConfigureAwait(false);
        await ExecuteAsync(connection, $"GRANT DB_DEVELOPER_ROLE TO {_options.Username}", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Drops the database when it exists; open sessions do not block it.</summary>
    public async Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        RequireIdentifier(databaseName);
        await using OracleConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);

        string? openMode = await ReadOpenModeAsync(connection, databaseName, cancellationToken).ConfigureAwait(false);

        if (openMode is null)
        {
            return;
        }

        if (openMode != Mounted)
        {
            await CloseDatabaseAsync(connection, databaseName, cancellationToken).ConfigureAwait(false);
        }

        await ExecuteAsync(connection, $"DROP PLUGGABLE DATABASE {databaseName} INCLUDING DATAFILES", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Copies a database. The source is read only while it is copied: a writable one is reopened, closing its sessions,
    /// and made writable again afterwards.
    /// </summary>
    public async Task CloneDatabaseAsync(string sourceDatabaseName, string targetDatabaseName, CancellationToken cancellationToken = default)
    {
        RequireIdentifier(sourceDatabaseName);
        RequireIdentifier(targetDatabaseName);
        await using OracleConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);

        string openMode =
            await ReadOpenModeAsync(connection, sourceDatabaseName, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The database {sourceDatabaseName} does not exist.");

        if (openMode != ReadOnly)
        {
            await ReopenDatabaseAsync(connection, sourceDatabaseName, ReadOnly, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            string[] folders = await ReadFileFoldersAsync(connection, sourceDatabaseName, cancellationToken).ConfigureAwait(false);
            var conversions = folders.Select(x => $"'{x.Replace("'", "''")}', '{DataFolder}/{targetDatabaseName}/'");

            await ExecuteAsync
            (
                connection,
                $"CREATE PLUGGABLE DATABASE {targetDatabaseName} FROM {sourceDatabaseName} FILE_NAME_CONVERT = ({string.Join(", ", conversions)})",
                cancellationToken
            )
            .ConfigureAwait(false);

            await OpenDatabaseAsync(connection, targetDatabaseName, ReadWrite, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (openMode != ReadOnly)
            {
                await ReopenDatabaseAsync(connection, sourceDatabaseName, ReadWrite, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Imports a Data Pump file into <see cref="OracleTestContainerOptions.Username"/> of an existing database.
    /// </summary>
    /// <param name="dumpSchema">The schema inside the dump, when it is not the user's.</param>
    public async Task RestoreDatabaseDumpAsync(string dumpFilePath, string databaseName, string? dumpSchema = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dumpFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        RequireIdentifier(databaseName);
        dumpSchema ??= _options.Username;
        RequireIdentifier(dumpSchema);

        await PrepareWorkDirectoryAsync(databaseName, cancellationToken).ConfigureAwait(false);

        string fileName = $"restore-{Guid.NewGuid():N}.dmp";
        string containerPath = $"{WorkFolder}/{fileName}";

        try
        {
            if (DumpFile.MountedPath(dumpFilePath, _options.DumpFolder, MountedDumpFolder) is { } mountedPath)
            {
                await ExecAsync(["cp", "-f", mountedPath, containerPath], cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await CopyIntoContainerAsync(DumpFile.ForCopy(dumpFilePath), containerPath, cancellationToken).ConfigureAwait(false);
            }

            // The user already exists, and the dump's tablespaces and storage clauses may not
            string[] command =
            [
                "impdp", DataPumpLogin(databaseName), $"directory={WorkDirectory}", $"dumpfile={fileName}", "nologfile=y",
                $"schemas={dumpSchema}", "exclude=user", "transform=segment_attributes:n"
            ];

            if (!dumpSchema.Equals(_options.Username, StringComparison.OrdinalIgnoreCase))
            {
                command = [.. command, $"remap_schema={dumpSchema}:{_options.Username}"];
            }

            await ExecAsync(command, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await ExecAsync(["rm", "-f", containerPath], CancellationToken.None).ConfigureAwait(false);
        }
    }

    // For the restore tests only: it produces the dump they restore
    internal async Task BackupDatabaseAsync(string databaseName, string dumpFilePath, CancellationToken cancellationToken = default)
    {
        await PrepareWorkDirectoryAsync(databaseName, cancellationToken).ConfigureAwait(false);

        string fileName = $"backup-{Guid.NewGuid():N}.dmp";
        await ExecAsync
        (
            ["expdp", DataPumpLogin(databaseName), $"directory={WorkDirectory}", $"dumpfile={fileName}", "nologfile=y", $"schemas={_options.Username}"],
            cancellationToken
        )
        .ConfigureAwait(false);

        byte[] dump = await _container.ReadFileAsync($"{WorkFolder}/{fileName}", cancellationToken).ConfigureAwait(false);
        await File.WriteAllBytesAsync(dumpFilePath, dump, cancellationToken).ConfigureAwait(false);
    }

    internal async Task OpenReadOnlyAsync(string databaseName, CancellationToken cancellationToken)
    {
        await using OracleConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);
        await ReopenDatabaseAsync(connection, databaseName, ReadOnly, cancellationToken).ConfigureAwait(false);
    }

    private string QuotedPassword =>
        _options.Password.Contains('"')
            ? throw new InvalidOperationException("An Oracle password cannot contain a double quote.")
            : $"\"{_options.Password}\"";

    private string DataSource(string serviceName) => $"{_container.Hostname}:{_container.GetMappedPublicPort(OracleBuilder.OraclePort)}/{serviceName}";

    private string DataPumpLogin(string databaseName) => $"system/{QuotedPassword}@//localhost:{OracleBuilder.OraclePort}/{databaseName}";

    private async Task PrepareWorkDirectoryAsync(string databaseName, CancellationToken cancellationToken)
    {
        RequireIdentifier(databaseName);
        await using OracleConnection connection = await OpenMaintenanceConnectionAsync(cancellationToken).ConfigureAwait(false);

        await ExecuteAsync(connection, $"ALTER SESSION SET CONTAINER = {databaseName}", cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, $"CREATE OR REPLACE DIRECTORY {WorkDirectory} AS '{WorkFolder}'", cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, $"GRANT READ, WRITE ON DIRECTORY {WorkDirectory} TO system", cancellationToken).ConfigureAwait(false);
    }

    private async Task CopyIntoContainerAsync(FileInfo file, string containerPath, CancellationToken cancellationToken)
    {
        // The copy keeps the file name: go through a folder per restore, then give the file its expected one
        string copyFolder = $"{WorkFolder}/copy-{Guid.NewGuid():N}";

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

    private async Task<OracleConnection> OpenMaintenanceConnectionAsync(CancellationToken cancellationToken)
    {
        string connectionString =
            new OracleConnectionStringBuilder
            {
                DataSource = DataSource(RootService),
                UserID = "SYS",
                Password = _options.Password,
                DBAPrivilege = "SYSDBA",
                Pooling = false
            }.ConnectionString;

        OracleConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        return connection;
    }

    private static async Task ExecuteAsync(OracleConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using OracleCommand command = connection.CreateCommand();
        command.CommandText = sql;
        // Copies of large databases outlast the default timeout
        command.CommandTimeout = 0;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task OpenDatabaseAsync(OracleConnection connection, string databaseName, string openMode, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, $"ALTER PLUGGABLE DATABASE {databaseName} OPEN {openMode}", cancellationToken).ConfigureAwait(false);
        // Without it the listener may not know the service yet when the first connection arrives
        await ExecuteAsync(connection, "ALTER SYSTEM REGISTER", cancellationToken).ConfigureAwait(false);
    }

    private static Task CloseDatabaseAsync(OracleConnection connection, string databaseName, CancellationToken cancellationToken) =>
        ExecuteAsync(connection, $"ALTER PLUGGABLE DATABASE {databaseName} CLOSE IMMEDIATE", cancellationToken);

    private static async Task ReopenDatabaseAsync(OracleConnection connection, string databaseName, string openMode, CancellationToken cancellationToken)
    {
        if (await ReadOpenModeAsync(connection, databaseName, cancellationToken).ConfigureAwait(false) != Mounted)
        {
            await CloseDatabaseAsync(connection, databaseName, cancellationToken).ConfigureAwait(false);
        }

        await OpenDatabaseAsync(connection, databaseName, openMode, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> ReadOpenModeAsync(OracleConnection connection, string databaseName, CancellationToken cancellationToken)
    {
        await using OracleCommand command = connection.CreateCommand();
        command.CommandText = "SELECT open_mode FROM v$pdbs WHERE name = UPPER(:name)";
        command.Parameters.Add("name", databaseName);

        return (string?)await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string[]> ReadFileFoldersAsync(OracleConnection connection, string databaseName, CancellationToken cancellationToken)
    {
        await using OracleCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT DISTINCT SUBSTR(name, 1, INSTR(name, '/', -1)) " +
            "FROM (SELECT name, con_id FROM v$datafile UNION ALL SELECT name, con_id FROM v$tempfile) " +
            "WHERE con_id = (SELECT con_id FROM v$pdbs WHERE name = UPPER(:name))";
        command.Parameters.Add("name", databaseName);

        await using OracleDataReader reader = (OracleDataReader)await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        List<string> folders = [];

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            folders.Add(reader.GetString(0));
        }

        return folders.ToArray();
    }

    // Names go into statements unquoted, where they cannot be parameters
    private static void RequireIdentifier(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!Identifier().IsMatch(name))
        {
            throw new ArgumentException($"'{name}' is not an unquoted Oracle identifier.", nameof(name));
        }
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_$#]{0,29}\z")]
    private static partial Regex Identifier();
}
