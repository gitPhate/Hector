using FluentAssertions;
using Hector.Testing.Fixtures.Tests.Shared;
using Npgsql;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class PostgreSQLDumpRestoreIntegrationTests(PostgreSQLDumpFixture dump) : DumpRestoreIntegrationTestsBase, IClassFixture<PostgreSQLDumpFixture>
    {
        protected override ISharedTestServer CreateServer(Func<string, CancellationToken, Task>? prepare) =>
            new TestServer(new PostgreSQLDatabaseOptions("harness") { DumpFilePath = dump.DumpFilePath, PrepareDatabaseAsync = prepare });

        protected override IFixtureOwnedDatabaseProvider CreateDedicatedProvider() =>
            new DedicatedPostgreSQLDatabaseProvider(new PostgreSQLDatabaseOptions("harness") { DumpFilePath = dump.DumpFilePath });

        protected override DbConnection CreateConnection(string connectionString) => new NpgsqlConnection(connectionString);

        [Fact]
        public async Task RestoreDatabaseDumpAsync_NoMountedFolder_CopiesTheDumpIntoTheContainer()
        {
            await using PostgreSQLTestContainer container = new(new PostgreSQLTestContainerOptions("harness"));
            await container.StartAsync();

            await container.RestoreDatabaseDumpAsync(dump.DumpFilePath, "harness");

            await using NpgsqlConnection connection = new(container.ConnectionString);
            await connection.OpenAsync();
            (await Sql.CountAsync(connection, "SELECT COUNT(*) FROM items")).Should().Be(1);
        }
    }
}
