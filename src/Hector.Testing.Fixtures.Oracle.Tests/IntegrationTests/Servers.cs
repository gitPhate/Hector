using Hector.Testing.Fixtures.Tests.Shared;
using Oracle.ManagedDataAccess.Client;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests.IntegrationTests;

internal sealed class TestServer(OracleDatabaseOptions options) : SharedOracleTestServer(options), ISharedTestServer;

public sealed class OracleDumpFixture : DumpFileFixture
{
    protected override Task CreateDumpAsync(string dumpFilePath) => CreateDumpAsync(dumpFilePath, "APP");

    /// <summary>Exports the schema of a user owning table <c>items</c> with one row.</summary>
    internal static async Task CreateDumpAsync(string dumpFilePath, string schema)
    {
        await using OracleTestContainer container = new(new OracleTestContainerOptions("source") { Username = schema });
        await container.StartAsync();

        await using (OracleConnection connection = new(container.ConnectionStringFor("source", pooling: false)))
        {
            await connection.OpenAsync();
            await Sql.ExecuteAsync(connection, "CREATE TABLE items (id int)");
            await Sql.ExecuteAsync(connection, "INSERT INTO items (id) VALUES (1)");
        }

        await container.BackupDatabaseAsync("source", dumpFilePath);
    }
}
