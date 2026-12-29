using FluentAssertions;
using System;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

public abstract class UpsertIntegrationTestsBase(DataDatabaseFixture fixture) : WriteIntegrationTestsBase(fixture)
{
    protected override Task<int> WriteAsync<T>(IAsyncDao dao, T[] items, string? tableName = null) =>
        dao.ExecuteUpsertAsync(items, tableName);

    [Fact]
    public virtual async Task ExecuteUpsertAsync_ExistingAndNewRows_UpdatesAndInsertsThem()
    {
        await ExecuteSqlAsync("INSERT INTO \"Items\" (\"Id\", \"Name\") VALUES (1, 'old'), (3, 'untouched')");

        await Dao.ExecuteUpsertAsync([new Item { Id = 1, Name = "new" }, new Item { Id = 2, Name = "two" }]);

        (await ReadRowsAsync<Item>("\"Items\"")).Should().BeEquivalentTo
        (
            [new Item { Id = 1, Name = "new" }, new Item { Id = 2, Name = "two" }, new Item { Id = 3, Name = "untouched" }]
        );
    }

    [Fact]
    public virtual async Task ExecuteUpsertAsync_EntityWithoutPrimaryKey_ThrowsNotSupportedException()
    {
        Func<Task> act = () => Dao.ExecuteUpsertAsync([new NoKeyRow { Code = "a" }]);

        await act.Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public virtual async Task ExecuteUpsertAsync_EntityWithOnlyKeyColumns_InsertsTheNewRows()
    {
        await ExecuteSqlAsync("INSERT INTO \"KeyOnlyRows\" (\"Id\", \"Kind\") VALUES (1, 1)");

        await Dao.ExecuteUpsertAsync([new KeyOnlyRow { Id = 1, Kind = 1 }, new KeyOnlyRow { Id = 2, Kind = 1 }]);

        (await ReadRowsAsync<KeyOnlyRow>("\"KeyOnlyRows\"")).Should().BeEquivalentTo
        (
            [new KeyOnlyRow { Id = 1, Kind = 1 }, new KeyOnlyRow { Id = 2, Kind = 1 }]
        );
    }
}
