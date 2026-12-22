using Hector.Testing.Fixtures.Tests.Shared;
using Npgsql;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests.IntegrationTests
{
    internal sealed class TestServer(PostgreSQLDatabaseOptions options) : SharedPostgreSQLTestServer(options), ISharedTestServer;

    public sealed class PostgreSQLDumpFixture : DumpFileFixture
    {
        protected override async Task CreateDumpAsync(string dumpFilePath)
        {
            await using PostgreSQLTestContainer container = new(new PostgreSQLTestContainerOptions("source"));
            await container.StartAsync();

            await using (NpgsqlConnection connection = new(container.ConnectionStringFor("source", pooling: false)))
            {
                await connection.OpenAsync();
                await Sql.ExecuteAsync(connection, "CREATE TABLE items (id int); INSERT INTO items (id) VALUES (1);");
            }

            await container.BackupDatabaseAsync("source", dumpFilePath);
        }
    }
}
