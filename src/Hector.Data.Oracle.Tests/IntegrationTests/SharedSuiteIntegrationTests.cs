using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Tests.Shared;
using Hector.Testing;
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
    // Bug #181
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_EmptyList_ReturnsZeroAndRunsNothing() => base.Write_EmptyList_ReturnsZeroAndRunsNothing();

    // Bug #183
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteUpsertAsync_EntityWithoutPrimaryKey_ThrowsNotSupportedException() => base.ExecuteUpsertAsync_EntityWithoutPrimaryKey_ThrowsNotSupportedException();

    // Bug #184
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteUpsertAsync_EntityWithOnlyKeyColumns_InsertsTheNewRows() => base.ExecuteUpsertAsync_EntityWithOnlyKeyColumns_InsertsTheNewRows();

    // Bug #190
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Binary_RoundTrips() => base.Write_Binary_RoundTrips();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteUpsertAsync_ExistingAndNewRows_UpdatesAndInsertsThem() => base.ExecuteUpsertAsync_ExistingAndNewRows_UpdatesAndInsertsThem();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Booleans_RoundTrips() => base.Write_Booleans_RoundTrips();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_ColumnNamesNeedingEscaping_WritesTheRows() => base.Write_ColumnNamesNeedingEscaping_WritesTheRows();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_DateTime2WithMilliseconds_KeepsThem() => base.Write_DateTime2WithMilliseconds_KeepsThem();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_DateTimes_RoundTrips() => base.Write_DateTimes_RoundTrips();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_DecimalsUnderItalianCulture_RoundTrips() => base.Write_DecimalsUnderItalianCulture_RoundTrips();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_DeclarationOrderDifferingFromColumnOrder_MatchesColumnsByName() => base.Write_DeclarationOrderDifferingFromColumnOrder_MatchesColumnsByName();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_FirstItemWithNullValues_SavesNull() => base.Write_FirstItemWithNullValues_SavesNull();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_InATransactionThatCompletes_CommitsTheRows() => base.Write_InATransactionThatCompletes_CommitsTheRows();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_InATransactionThatFails_RollsTheRowsBack() => base.Write_InATransactionThatFails_RollsTheRowsBack();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Numbers_RoundTrips() => base.Write_Numbers_RoundTrips();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_SchemaInTheOptions_WritesInThatSchema() => base.Write_SchemaInTheOptions_WritesInThatSchema();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_TableNameNeedingEscaping_WritesTheRows() => base.Write_TableNameNeedingEscaping_WritesTheRows();

    // Bug #185
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Text_RoundTrips() => base.Write_Text_RoundTrips();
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
