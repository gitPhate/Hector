using FluentAssertions;
using Hector.Testing.Fixtures.Tests.Shared;
using Oracle.ManagedDataAccess.Client;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleTestContainerIntegrationTests
{
    [Fact]
    public async Task CloneDatabaseAsync_WritableSource_CopiesItAndLeavesItWritable()
    {
        await using OracleTestContainer container = new(new OracleTestContainerOptions("harness"));
        await container.StartAsync();
        await using (OracleConnection source = new(container.ConnectionStringFor("harness", pooling: false)))
        {
            await source.OpenAsync();
            await Sql.ExecuteAsync(source, "CREATE TABLE items (id int)");
            await Sql.ExecuteAsync(source, "INSERT INTO items (id) VALUES (1)");
        }

        await container.CloneDatabaseAsync("harness", "copy");

        await using OracleConnection copy = new(container.ConnectionStringFor("copy", pooling: false));
        await copy.OpenAsync();
        await using OracleConnection reopened = new(container.ConnectionStringFor("harness", pooling: false));
        await reopened.OpenAsync();
        await Sql.ExecuteAsync(reopened, "INSERT INTO items (id) VALUES (2)");
        (await Sql.CountAsync(copy, "SELECT COUNT(*) FROM items")).Should().Be(1);
        (await Sql.CountAsync(reopened, "SELECT COUNT(*) FROM items")).Should().Be(2);
    }
}
