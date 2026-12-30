using Hector.Data.Oracle.Tests.IntegrationTests;
using Hector.Data.Tests.Shared;
using Hector.Testing.Fixtures.Oracle;
using Microsoft.Extensions.DependencyInjection;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyFixture(typeof(OracleDataTestServer))]

namespace Hector.Data.Oracle.Tests.IntegrationTests;

public sealed class OracleDataTestServer()
    : SharedOracleTestServer(new OracleDatabaseOptions("data") { PrepareDatabaseAsync = Schema.CreateAsync });

public sealed class OracleDataFixture(OracleDataTestServer server) : DataDatabaseFixture(server)
{
    // NUMBER(9) is read as int, so the scalar needs no conversion
    public override string SessionIdQuery => "SELECT CAST(SYS_CONTEXT('USERENV', 'SID') AS NUMBER(9)) FROM dual";

    // Needs the serial number too: see KillSessionAsync
    public override string KillSessionStatement(int sessionId) => throw new NotSupportedException();

    // The library writes the schema unquoted, which Oracle reads as upper case
    public override string CustomSchemaName => CustomSchema.ToUpperInvariant();

    public override string UnreachableConnectionString
    {
        get
        {
            OracleConnectionStringBuilder builder = new(Context.ConnectionString);
            builder.DataSource = builder.DataSource[..(builder.DataSource.LastIndexOf('/') + 1)] + "missing_database";

            return builder.ConnectionString;
        }
    }

    public override string Batch(string first, string second) => $"BEGIN {first}; {second}; END;";

    public override DbConnection CreateConnection(string connectionString) => new OracleConnection(connectionString);

    public override async Task KillSessionAsync(int sessionId)
    {
        await using OracleConnection connection = new(Schema.SystemConnectionString(Context.ConnectionString));
        await connection.OpenAsync();

        await using OracleCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT serial# FROM v$session WHERE sid = {sessionId}";
        int serial = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.CommandText = $"ALTER SYSTEM KILL SESSION '{sessionId},{serial}' IMMEDIATE";
        await command.ExecuteNonQueryAsync();
    }

    protected override void AddProviderAsyncDao(IServiceCollection services, AsyncDaoOptions options) =>
        services.AddOracleAsyncDao(options);
}

/// <summary>Written by hand, so that a mapping bug breaks only the type mapping tests.</summary>
internal static class Schema
{
    private static readonly string[] _statements =
    [
        "CREATE TABLE \"Items\" (\"Id\" NUMBER(10) PRIMARY KEY, \"Name\" NVARCHAR2(50))",
        "CREATE TABLE \"NumberRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"ByteValue\" NUMBER(3), \"ShortValue\" NUMBER(5), \"IntegerValue\" NUMBER(10), \"LongValue\" NUMBER(19), \"FloatValue\" NUMBER(15, 4), \"DoubleValue\" NUMBER(20, 6), \"DecimalValue\" NUMBER(18, 5), \"NumericValue\" NUMBER(12, 4))",
        "CREATE TABLE \"TextRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"StringValue\" NVARCHAR2(100), \"ClobValue\" NCLOB)",
        "CREATE TABLE \"DateRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"DateTimeValue\" DATE, \"DateTime2Value\" TIMESTAMP)",
        "CREATE TABLE \"BinaryRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"ByteArrayValue\" BLOB, \"BlobValue\" BLOB)",
        "CREATE TABLE \"BooleanRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"Flag\" NUMBER(1))",
        "CREATE TABLE \"NoKeyRows\" (\"Code\" NVARCHAR2(10))",
        "CREATE TABLE \"KeyOnlyRows\" (\"Id\" NUMBER(10), \"Kind\" NUMBER(10), PRIMARY KEY (\"Id\", \"Kind\"))",
        "CREATE TABLE \"ShapedRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"Caption\" NVARCHAR2(50), \"Quantity\" NUMBER(10) NOT NULL)",
        "CREATE TABLE \"Order Details\" (\"Id\" NUMBER(10) PRIMARY KEY, \"Note\" NVARCHAR2(50))",
        "CREATE TABLE \"ReservedRows\" (\"Order\" NUMBER(10) PRIMARY KEY, \"Unit Price\" NUMBER(10) NOT NULL)",
        "CREATE TABLE \"PreciseRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"Moment\" TIMESTAMP NOT NULL, \"DecimalValue\" NUMBER(18, 5) NOT NULL, \"NumericValue\" NUMBER(12, 4) NOT NULL)",
        "CREATE TABLE \"TextKeyRows\" (\"Code\" VARCHAR2(50) PRIMARY KEY, \"Note\" NVARCHAR2(50))"
    ];

    // Only an administrator can create the second schema
    private static readonly string[] _systemStatements =
    [
        "CREATE USER CUSTOM NO AUTHENTICATION QUOTA UNLIMITED ON users",
        "CREATE TABLE CUSTOM.\"SchemaRows\" (\"Id\" NUMBER(10) PRIMARY KEY, \"Name\" NVARCHAR2(50))",
        "GRANT SELECT, INSERT, UPDATE, DELETE ON CUSTOM.\"SchemaRows\" TO APP"
    ];

    public static string SystemConnectionString(string connectionString) =>
        new OracleConnectionStringBuilder(connectionString) { UserID = "SYSTEM", Pooling = false }.ConnectionString;

    public static async Task CreateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connectionString, _statements, cancellationToken);

        // SYSTEM has the same password as the owner of the tables
        await ExecuteAsync(SystemConnectionString(connectionString), _systemStatements, cancellationToken);
    }

    private static async Task ExecuteAsync(string connectionString, string[] statements, CancellationToken cancellationToken)
    {
        await using OracleConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);

        foreach (string sql in statements)
        {
            await using OracleCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
