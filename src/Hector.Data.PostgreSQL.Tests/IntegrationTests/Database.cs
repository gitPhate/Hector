using Hector.Data.PostgreSQL.Tests.IntegrationTests;
using Hector.Data.Tests.Shared;
using Hector.Testing.Fixtures.PostgreSQL;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyFixture(typeof(PostgreSQLDataTestServer))]

namespace Hector.Data.PostgreSQL.Tests.IntegrationTests;

public sealed class PostgreSQLDataTestServer()
    : SharedPostgreSQLTestServer(new PostgreSQLDatabaseOptions("data") { PrepareDatabaseAsync = Schema.CreateAsync });

public sealed class PostgreSQLDataFixture(PostgreSQLDataTestServer server) : DataDatabaseFixture(server)
{
    public override string SessionIdQuery => "SELECT pg_backend_pid()";

    // Waits for the session to be gone
    public override string KillSessionStatement(int sessionId) => $"SELECT pg_terminate_backend({sessionId}, 10000)";

    public override DbConnection CreateConnection(string connectionString) => new NpgsqlConnection(connectionString);

    protected override void AddProviderAsyncDao(IServiceCollection services, AsyncDaoOptions options) =>
        services.AddPostgreSQLAsyncDao(options);
}

/// <summary>Written by hand, so that a mapping bug breaks only the type mapping tests.</summary>
internal static class Schema
{
    private const string Sql =
        """
        CREATE TABLE "Items" ("Id" integer PRIMARY KEY, "Name" varchar(50));
        CREATE TABLE "NumberRows" ("Id" integer PRIMARY KEY, "ByteValue" smallint, "ShortValue" smallint, "IntegerValue" integer, "LongValue" bigint, "FloatValue" real, "DoubleValue" double precision, "DecimalValue" numeric(18, 5), "NumericValue" numeric(12, 4));
        CREATE TABLE "TextRows" ("Id" integer PRIMARY KEY, "StringValue" varchar(100), "ClobValue" text);
        CREATE TABLE "DateRows" ("Id" integer PRIMARY KEY, "DateTimeValue" timestamp, "DateTime2Value" timestamp);
        CREATE TABLE "BinaryRows" ("Id" integer PRIMARY KEY, "ByteArrayValue" bytea, "BlobValue" bytea);
        CREATE TABLE "BooleanRows" ("Id" integer PRIMARY KEY, "Flag" boolean);
        CREATE TABLE "NoKeyRows" ("Code" varchar(10));
        CREATE TABLE "KeyOnlyRows" ("Id" integer, "Kind" integer, PRIMARY KEY ("Id", "Kind"));
        CREATE TABLE "ShapedRows" ("Id" integer PRIMARY KEY, "Caption" varchar(50), "Quantity" integer NOT NULL);
        CREATE TABLE "Order Details" ("Id" integer PRIMARY KEY, "Note" varchar(50));
        CREATE TABLE "ReservedRows" ("Order" integer PRIMARY KEY, "Unit Price" integer NOT NULL);
        CREATE TABLE "PreciseRows" ("Id" integer PRIMARY KEY, "Moment" timestamp NOT NULL, "DecimalValue" numeric(18, 5) NOT NULL, "NumericValue" numeric(12, 4) NOT NULL);
        CREATE SCHEMA custom;
        CREATE TABLE custom."SchemaRows" ("Id" integer PRIMARY KEY, "Name" varchar(50));
        CREATE TABLE lower_rows (id integer PRIMARY KEY, caption varchar(50));
        CREATE TABLE "RealItems" ("Id" real, "Name" varchar(50));
        CREATE TABLE "BigintItems" ("Id" bigint, "Name" varchar(50));
        CREATE TABLE "JsonItems" ("Id" integer, "Name" json);
        CREATE TYPE mood AS ENUM ('happy', 'sad');
        CREATE TABLE "EnumItems" ("Id" integer, "Name" mood);
        CREATE TABLE "DateMoments" ("Id" integer, "Moment" date);
        CREATE TABLE "ZonedMoments" ("Id" integer, "Moment" timestamptz);
        CREATE TABLE custom."RealItems" ("Id" real, "Name" varchar(50));
        CREATE TABLE lower_real_rows (id real, caption varchar(50));
        """;

    public static async Task CreateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using NpgsqlCommand command = new(Sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
