using Hector.Data.SqlServer.Tests.IntegrationTests;
using Hector.Data.Tests.Shared;
using Hector.Testing.Fixtures.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyFixture(typeof(SqlServerDataTestServer))]

namespace Hector.Data.SqlServer.Tests.IntegrationTests;

public sealed class SqlServerDataTestServer()
    : SharedSqlServerTestServer(new SqlServerDatabaseOptions("data") { PrepareDatabaseAsync = Schema.CreateAsync });

public sealed class SqlServerDataFixture(SqlServerDataTestServer server) : DataDatabaseFixture(server)
{
    public override string SessionIdQuery => "SELECT CAST(@@SPID AS int)";

    public override string KillSessionStatement(int sessionId) => $"KILL {sessionId}";

    public override DbConnection CreateConnection(string connectionString) => new SqlConnection(connectionString);

    protected override void AddProviderAsyncDao(IServiceCollection services, AsyncDaoOptions options) =>
        services.AddSqlServerAsyncDao(options);
}

/// <summary>Written by hand, so that a mapping bug breaks only the type mapping tests.</summary>
internal static class Schema
{
    // The table types the upsert needs are created here too, so that it does not depend on TableTypeHelper
    private static readonly (string Table, string Columns)[] _tables =
    [
        ("Items", "[Id] int NOT NULL PRIMARY KEY, [Name] nvarchar(50) NULL"),
        ("NumberRows", "[Id] int NOT NULL PRIMARY KEY, [ByteValue] tinyint NULL, [ShortValue] smallint NULL, [IntegerValue] int NULL, [LongValue] bigint NULL, [FloatValue] real NULL, [DoubleValue] float NULL, [DecimalValue] decimal(18, 5) NULL, [NumericValue] numeric(12, 4) NULL"),
        ("TextRows", "[Id] int NOT NULL PRIMARY KEY, [StringValue] nvarchar(100) NULL, [ClobValue] nvarchar(max) NULL"),
        ("DateRows", "[Id] int NOT NULL PRIMARY KEY, [DateTimeValue] datetime NULL, [DateTime2Value] datetime2 NULL"),
        ("BinaryRows", "[Id] int NOT NULL PRIMARY KEY, [ByteArrayValue] varbinary(max) NULL, [BlobValue] varbinary(max) NULL"),
        ("BooleanRows", "[Id] int NOT NULL PRIMARY KEY, [Flag] bit NULL"),
        ("NoKeyRows", "[Code] nvarchar(10) NULL"),
        ("KeyOnlyRows", "[Id] int NOT NULL, [Kind] int NOT NULL, PRIMARY KEY ([Id], [Kind])"),
        ("ShapedRows", "[Id] int NOT NULL PRIMARY KEY, [Caption] nvarchar(50) NULL, [Quantity] int NOT NULL"),
        ("Order Details", "[Id] int NOT NULL PRIMARY KEY, [Note] nvarchar(50) NULL"),
        ("ReservedRows", "[Order] int NOT NULL PRIMARY KEY, [Unit Price] int NOT NULL"),
        ("PreciseRows", "[Id] int NOT NULL PRIMARY KEY, [Moment] datetime2 NOT NULL, [DecimalValue] decimal(18, 5) NOT NULL, [NumericValue] numeric(12, 4) NOT NULL")
    ];

    public static async Task CreateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);

        foreach ((string table, string columns) in _tables)
        {
            await ExecuteAsync($"CREATE TABLE dbo.[{table}] ({columns})");
            await ExecuteAsync($"CREATE TYPE dbo.[T_{table}] AS TABLE ({columns})");
        }

        await ExecuteAsync($"CREATE SCHEMA [{DataDatabaseFixture.CustomSchema}]");
        await ExecuteAsync($"CREATE TABLE [{DataDatabaseFixture.CustomSchema}].[SchemaRows] ([Id] int NOT NULL PRIMARY KEY, [Name] nvarchar(50) NULL)");
        await ExecuteAsync($"CREATE TYPE [{DataDatabaseFixture.CustomSchema}].[T_SchemaRows] AS TABLE ([Id] int NOT NULL PRIMARY KEY, [Name] nvarchar(50) NULL)");

        async Task ExecuteAsync(string sql)
        {
            await using SqlCommand command = new(sql, connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
