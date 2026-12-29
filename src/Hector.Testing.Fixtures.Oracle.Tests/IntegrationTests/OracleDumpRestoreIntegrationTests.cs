using FluentAssertions;
using Hector.Testing.Fixtures.Tests.Shared;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Data.Common;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleDumpRestoreIntegrationTests(OracleDumpFixture dump) : DumpRestoreIntegrationTestsBase, IClassFixture<OracleDumpFixture>
{
    protected override ISharedTestServer CreateServer(Func<string, CancellationToken, Task>? prepare) =>
        new TestServer(new OracleDatabaseOptions("harness") { DumpFilePath = dump.DumpFilePath, PrepareDatabaseAsync = prepare });

    protected override IFixtureOwnedDatabaseProvider CreateDedicatedProvider() =>
        new DedicatedOracleDatabaseProvider(new OracleDatabaseOptions("harness") { DumpFilePath = dump.DumpFilePath });

    protected override DbConnection CreateConnection(string connectionString) => new OracleConnection(connectionString);

    [Fact]
    public async Task RestoreDatabaseDumpAsync_NoMountedFolder_CopiesTheDumpIntoTheContainer()
    {
        await using OracleTestContainer container = new(new OracleTestContainerOptions("harness"));
        await container.StartAsync();

        await container.RestoreDatabaseDumpAsync(dump.DumpFilePath, "harness");

        await using OracleConnection connection = new(container.ConnectionString);
        await connection.OpenAsync();
        (await Sql.CountAsync(connection, "SELECT COUNT(*) FROM items")).Should().Be(1);
    }

    [Fact]
    public async Task AcquireAsync_DumpOfAnotherSchema_RestoresItIntoTheSchema()
    {
        using TempFolder folder = new();
        string dumpFilePath = Path.Combine(folder.Path, "other.dump");
        await OracleDumpFixture.CreateDumpAsync(dumpFilePath, "SOURCE_OWNER");
        await using DedicatedOracleDatabaseProvider provider = new(new OracleDatabaseOptions("harness")
        {
            DumpFilePath = dumpFilePath,
            DumpSchema = "SOURCE_OWNER"
        });

        await using TestDatabaseLease lease = await provider.AcquireAsync(false);

        await using OracleConnection connection = new(lease.ConnectionString);
        await connection.OpenAsync();
        (await Sql.CountAsync(connection, "SELECT COUNT(*) FROM app.items")).Should().Be(1);
    }
}
