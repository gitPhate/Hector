using FluentAssertions;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

public abstract class BulkCopyIntegrationTestsBase(DataDatabaseFixture fixture) : WriteIntegrationTestsBase(fixture)
{
    protected override Task<int> WriteAsync<T>(IAsyncDao dao, T[] items, string? tableName = null) =>
        dao.ExecuteBulkCopyAsync(items, tableName);

    [Fact]
    public virtual async Task ExecuteBulkCopyAsync_EntityWithoutPrimaryKey_WritesTheRows()
    {
        await Dao.ExecuteBulkCopyAsync([new NoKeyRow { Code = "a" }, new NoKeyRow { Code = "a" }]);

        (await CountAsync("\"NoKeyRows\"")).Should().Be(2);
    }
}
