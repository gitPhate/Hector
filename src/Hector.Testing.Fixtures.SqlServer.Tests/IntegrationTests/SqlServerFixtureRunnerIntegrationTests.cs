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
    public class SqlServerFixtureRunnerIntegrationTests : FixtureRunnerIntegrationTestsBase
    {
        protected override IFixtureOwnedDatabaseProvider CreateProvider(Func<string, CancellationToken, Task> prepare) =>
            new DedicatedSqlServerDatabaseProvider(new SqlServerDatabaseOptions("harness") { PrepareDatabaseAsync = prepare });

        protected override DbConnection CreateConnection(string connectionString) => new SqlConnection(connectionString);

        [Fact]
        public Task ExecuteSqlFileAsync_TableWithATrigger_FiresItOnlyAfterTheFile() =>
            RunWithDaoAsync
            (
                [
                    "CREATE TABLE items (id int PRIMARY KEY)",
                    "CREATE TABLE audit (item_id int)",
                    "CREATE TRIGGER items_audit ON items AFTER INSERT AS INSERT INTO audit (item_id) SELECT id FROM inserted"
                ],
                async (provider, dao) =>
                {
                    using TempFolder folder = new();

                    await provider.ExecuteSqlFileAsync(dao, folder.WriteFile("fixture.sql", "INSERT INTO items (id) VALUES (1);"));
                    int auditedByTheFile = await dao.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit");
                    await dao.ExecuteNonQueryAsync("INSERT INTO items (id) VALUES (2)");

                    auditedByTheFile.Should().Be(0);
                    (await dao.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit")).Should().Be(1);
                }
            );
    }
}
