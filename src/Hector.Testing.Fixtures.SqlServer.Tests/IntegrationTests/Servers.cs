using Hector.Testing.Fixtures.Tests.Shared;
using Microsoft.Data.SqlClient;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer.Tests.IntegrationTests
{
    internal sealed class TestServer(SqlServerDatabaseOptions options) : SharedSqlServerTestServer(options), ISharedTestServer;

    public sealed class SqlServerDumpFixture : DumpFileFixture
    {
        protected override async Task CreateDumpAsync(string dumpFilePath)
        {
            await using SqlServerTestContainer container = new(new SqlServerTestContainerOptions("source"));
            await container.StartAsync();

            await using (SqlConnection connection = new(container.ConnectionStringFor("source", pooling: false)))
            {
                await connection.OpenAsync();
                await Sql.ExecuteAsync(connection, "CREATE TABLE items (id int); INSERT INTO items (id) VALUES (1);");
            }

            await container.BackupDatabaseAsync("source", dumpFilePath);
        }
    }
}
