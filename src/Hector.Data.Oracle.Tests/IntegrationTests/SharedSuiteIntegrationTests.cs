using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Tests.Shared;
using Hector.Testing;
using System;
using System.Threading.Tasks;

namespace Hector.Data.Oracle.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleBulkCopyIntegrationTests(OracleDataFixture fixture)
    : BulkCopyIntegrationTestsBase(fixture), IClassFixture<OracleDataFixture>
{
    // The bulk copy does not escape the table name: the other tests pass it escaped, so as not to fail for that
    protected override Task<int> WriteAsync<T>(IAsyncDao dao, T[] items, string? tableName = null) =>
        base.WriteAsync(dao, items, tableName ?? dao.DaoHelper.EscapeValue(EntityHelper.GetEntityTableName<T>()));

    [Fact]
    public override async Task ExecuteBulkCopyAsync_EntityWithoutPrimaryKey_WritesTheRows()
    {
        await Dao.ExecuteBulkCopyAsync([new NoKeyRow { Code = "a" }, new NoKeyRow { Code = "a" }], "\"NoKeyRows\"");

        (await CountAsync("\"NoKeyRows\"")).Should().Be(2);
    }

    // Bug #179
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteBulkCopyAsync_TableNameOfTheEntity_IsEscaped()
    {
        await Dao.ExecuteBulkCopyAsync([new SpacedTableRow { Id = 1, Note = "n" }]);

        (await CountAsync("\"Order Details\"")).Should().Be(1);
    }

    // Bug #154
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Numbers_RoundTrips() => base.Write_Numbers_RoundTrips();

    // Bug #180
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_ColumnNamesNeedingEscaping_WritesTheRows() => base.Write_ColumnNamesNeedingEscaping_WritesTheRows();

    // Bug #181
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_EmptyList_ReturnsZeroAndRunsNothing() => base.Write_EmptyList_ReturnsZeroAndRunsNothing();

    // Bug #182
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_FirstItemWithNullValues_SavesNull() => base.Write_FirstItemWithNullValues_SavesNull();
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleUpsertIntegrationTests(OracleDataFixture fixture)
    : UpsertIntegrationTestsBase(fixture), IClassFixture<OracleDataFixture>
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await ExecuteSqlAsync("DELETE FROM \"TextKeyRows\"");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ExecuteUpsertAsync_DuplicateKey_ThrowsArgumentExceptionAndLeavesTheTableUnchanged(int id)
    {
        await ExecuteSqlAsync("INSERT INTO \"Items\" (\"Id\", \"Name\") VALUES (1, 'old')");

        Func<Task> act = () => Dao.ExecuteUpsertAsync([new Item { Id = id, Name = "first" }, new Item { Id = id, Name = "last" }]);

        await act.Should().ThrowAsync<ArgumentException>();
        (await ReadRowsAsync<Item>("\"Items\"")).Should().BeEquivalentTo([new Item { Id = 1, Name = "old" }]);
    }

    // No table: the keys are compared before the connection is opened
    [Fact]
    public async Task ExecuteUpsertAsync_CompositeKeyEqualOnceConverted_ThrowsArgumentException()
    {
        DateTime moment = new(2024, 2, 29, 13, 45, 59);

        Func<Task> act = () => Dao.ExecuteUpsertAsync
        (
            [
                new CompositeKeyRow { Hash = [1, 2], Moment = moment.AddMilliseconds(100) },
                new CompositeKeyRow { Hash = [1, 2], Moment = moment.AddMilliseconds(900) }
            ]
        );

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task ExecuteUpsertAsync_PropertyWithoutDbType_ThrowsNotSupportedException()
    {
        Func<Task> act = () => Dao.ExecuteUpsertAsync([new UntypedRow { Id = 1 }]);

        await act.Should().ThrowAsync<NotSupportedException>();
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("\u00e0\u00e8\u00ec \u20ac \u65e5\u672c")]
    public async Task ExecuteUpsertAsync_StringKey_InsertsThenUpdatesTheRow(string code)
    {
        await Dao.ExecuteUpsertAsync([new TextKeyRow { Code = code, Note = "old" }]);
        await Dao.ExecuteUpsertAsync([new TextKeyRow { Code = code, Note = "new" }]);

        (await ReadRowsAsync<TextKeyRow>("\"TextKeyRows\"")).Should().BeEquivalentTo([new TextKeyRow { Code = code, Note = "new" }]);
    }
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleQueryIntegrationTests(OracleDataFixture fixture)
    : QueryIntegrationTestsBase(fixture), IClassFixture<OracleDataFixture>
{
    // Bug #192
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteNonQueryAsync_ParametersInAnotherOrder_BindsThemByName() => base.ExecuteNonQueryAsync_ParametersInAnotherOrder_BindsThemByName();
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleTransactionIntegrationTests(OracleDataFixture fixture)
    : TransactionIntegrationTestsBase(fixture), IClassFixture<OracleDataFixture>;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleTypeMappingIntegrationTests(OracleDataFixture fixture)
    : TypeMappingIntegrationTestsBase(fixture), IClassFixture<OracleDataFixture>
{
    // Bug #191
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task MapDbTypeToSqlType_StringWithoutMaxLength_IsAcceptedByTheDatabase() => base.MapDbTypeToSqlType_StringWithoutMaxLength_IsAcceptedByTheDatabase();
}
