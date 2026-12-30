using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Testing;
using Npgsql;
using System.Data.Common;
using System.Threading.Tasks;

namespace Hector.Data.PostgreSQL.Tests.IntegrationTests;

[EntityInfo(TableName = "lower_rows")]
public class MixedCaseRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Caption", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Caption { get; set; }
}

/// <summary>Without escaping PostgreSQL folds the names to lower case.</summary>
[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class IgnoreEscapeIntegrationTests(PostgreSQLDataFixture fixture) : IClassFixture<PostgreSQLDataFixture>, IAsyncLifetime
{
    private IAsyncDao Dao => fixture.NewDao("public", ignoreEscape: true);

    public async ValueTask InitializeAsync() => await ExecuteScalarAsync("DELETE FROM lower_rows");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<object?> ExecuteScalarAsync(string sql)
    {
        await using DbConnection connection = await fixture.OpenConnectionAsync();
        await using NpgsqlCommand command = new(sql, (NpgsqlConnection)connection);
        return await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_IgnoreEscape_WritesTheRows()
    {
        await Dao.ExecuteBulkCopyAsync([new MixedCaseRow { Id = 1, Caption = "one" }]);

        (await ExecuteScalarAsync("SELECT caption FROM lower_rows WHERE id = 1")).Should().Be("one");
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_IgnoreEscapeWithAMismatchedTable_StoresTheValue()
    {
        await ExecuteScalarAsync("DELETE FROM lower_real_rows");

        await Dao.ExecuteBulkCopyAsync([new MixedCaseRow { Id = 7 }], "Lower_Real_Rows");

        (await ExecuteScalarAsync("SELECT id::text FROM lower_real_rows")).Should().Be("7");
    }

    [Fact]
    public async Task ExecuteUpsertAsync_IgnoreEscape_UpdatesTheRows()
    {
        await ExecuteScalarAsync("INSERT INTO lower_rows (id, caption) VALUES (1, 'old')");

        await Dao.ExecuteUpsertAsync([new MixedCaseRow { Id = 1, Caption = "new" }]);

        (await ExecuteScalarAsync("SELECT caption FROM lower_rows WHERE id = 1")).Should().Be("new");
    }

    // Bug #148
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteSelectQueryAsync_LowerCaseColumnNames_MapsThem()
    {
        await ExecuteScalarAsync("INSERT INTO lower_rows (id, caption) VALUES (1, 'one')");
        MixedCaseRow[] rows = [];

        await Dao.ExecuteInTransactionAsync(async dao => rows = await dao.ExecuteSelectQueryAsync<MixedCaseRow>("SELECT Id, Caption FROM lower_rows"));

        rows.Should().BeEquivalentTo([new MixedCaseRow { Id = 1, Caption = "one" }]);
    }
}
