using FluentAssertions;
using Hector.Data;
using Hector.Testing.Fixtures.Tests.Shared;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleFixtureRunnerIntegrationTests : FixtureRunnerIntegrationTestsBase
{
    private const string CreateParents = "CREATE TABLE parents (id int PRIMARY KEY)";
    private const string CreateChildren = "CREATE TABLE children (id int PRIMARY KEY, parent_id int NOT NULL, FOREIGN KEY (parent_id) REFERENCES parents (id))";

    protected override IFixtureOwnedDatabaseProvider CreateProvider(Func<string, CancellationToken, Task> prepare) =>
        new DedicatedOracleDatabaseProvider(new OracleDatabaseOptions("harness") { PrepareDatabaseAsync = prepare });

    protected override DbConnection CreateConnection(string connectionString) => new OracleConnection(connectionString);

    private Task<int> CountEnabledForeignKeysAsync(string connectionString) =>
        CountAsync(connectionString, "user_constraints WHERE constraint_type = 'R' AND status = 'ENABLED'");

    [Fact]
    public Task ExecuteSqlFileAsync_FailingStatement_LeavesNoRowAndTheKeysEnabled() =>
        RunWithDaoAsync
        (
            [CreateParents, CreateChildren],
            async (provider, dao) =>
            {
                using TempFolder folder = new();
                string filePath = folder.WriteFile("fixture.sql", "INSERT INTO parents (id) VALUES (10);", "INSERT INTO missing (id) VALUES (1);");

                Func<Task> act = () => provider.ExecuteSqlFileAsync(dao, filePath);

                (await act.Should().ThrowAsync<OracleException>()).Which.Number.Should().Be(942);
                (await CountAsync(dao.ConnectionString, "parents")).Should().Be(0);
                (await CountEnabledForeignKeysAsync(dao.ConnectionString)).Should().Be(1);
            }
        );

    [Fact]
    public Task ExecuteSqlFileAsync_RowsBreakingAForeignKey_ThrowsAndKeepsThem() =>
        RunWithDaoAsync
        (
            [CreateParents, CreateChildren],
            async (provider, dao) =>
            {
                using TempFolder folder = new();
                string filePath = folder.WriteFile("fixture.sql", "INSERT INTO children (id, parent_id) VALUES (1, 10);");

                Func<Task> act = () => provider.ExecuteSqlFileAsync(dao, filePath);

                await act.Should().ThrowAsync<OracleException>().WithMessage("*ORA-02298*");
                (await CountAsync(dao.ConnectionString, "children")).Should().Be(1);
                (await CountEnabledForeignKeysAsync(dao.ConnectionString)).Should().Be(0);
            }
        );

    [Fact]
    public Task ExecuteSqlFileAsync_TableWithATrigger_FiresItOnlyAfterTheFile() =>
        RunWithDaoAsync
        (
            [
                "CREATE TABLE items (id int PRIMARY KEY)",
                "CREATE TABLE audits (item_id int)",
                "CREATE TRIGGER items_audit AFTER INSERT ON items FOR EACH ROW BEGIN INSERT INTO audits (item_id) VALUES (:new.id); END;"
            ],
            async (provider, dao) =>
            {
                using TempFolder folder = new();

                await provider.ExecuteSqlFileAsync(dao, folder.WriteFile("fixture.sql", "INSERT INTO items (id) VALUES (1);"));
                int auditedByTheFile = await CountAsync(dao.ConnectionString, "audits");
                await dao.ExecuteNonQueryAsync("INSERT INTO items (id) VALUES (2)");

                auditedByTheFile.Should().Be(0);
                (await CountAsync(dao.ConnectionString, "audits")).Should().Be(1);
            }
        );
}
