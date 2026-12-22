using FluentAssertions;
using Hector.Testing.Fixtures.Tests.Shared;
using Microsoft.Data.SqlClient;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class SqlServerDumpRestoreIntegrationTests(SqlServerDumpFixture dump) : DumpRestoreIntegrationTestsBase, IClassFixture<SqlServerDumpFixture>
    {
        protected override ISharedTestServer CreateServer(Func<string, CancellationToken, Task>? prepare) =>
            new TestServer(new SqlServerDatabaseOptions("harness") { DumpFilePath = dump.DumpFilePath, PrepareDatabaseAsync = prepare });

        protected override IFixtureOwnedDatabaseProvider CreateDedicatedProvider() =>
            new DedicatedSqlServerDatabaseProvider(new SqlServerDatabaseOptions("harness") { DumpFilePath = dump.DumpFilePath });

        protected override DbConnection CreateConnection(string connectionString) => new SqlConnection(connectionString);

        [Fact]
        public async Task RestoreDatabaseDumpAsync_NoMountedFolder_CopiesTheDumpIntoTheContainer()
        {
            await using SqlServerTestContainer container = new(new SqlServerTestContainerOptions("harness"));
            await container.StartAsync();

            await container.RestoreDatabaseDumpAsync(dump.DumpFilePath, "harness");

            await using SqlConnection connection = new(container.ConnectionString);
            await connection.OpenAsync();
            (await Sql.CountAsync(connection, "SELECT COUNT(*) FROM items")).Should().Be(1);
        }
    }
}
