using Hector.Data.Tests.Shared;
using Hector.Testing;
using System.Threading.Tasks;

namespace Hector.Data.SqlServer.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class SqlServerBulkCopyIntegrationTests(SqlServerDataFixture fixture)
    : BulkCopyIntegrationTestsBase(fixture), IClassFixture<SqlServerDataFixture>
{
    // Bug #164
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_DeclarationOrderDifferingFromColumnOrder_MatchesColumnsByName() => base.Write_DeclarationOrderDifferingFromColumnOrder_MatchesColumnsByName();

    // Bug #169
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_InATransactionThatCompletes_CommitsTheRows() => base.Write_InATransactionThatCompletes_CommitsTheRows();

    // Bug #169
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_InATransactionThatFails_RollsTheRowsBack() => base.Write_InATransactionThatFails_RollsTheRowsBack();

    // Bug #168
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_SchemaInTheOptions_WritesInThatSchema() => base.Write_SchemaInTheOptions_WritesInThatSchema();
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class SqlServerUpsertIntegrationTests(SqlServerDataFixture fixture)
    : UpsertIntegrationTestsBase(fixture), IClassFixture<SqlServerDataFixture>
{
    // Bug #165
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteUpsertAsync_EntityWithOnlyKeyColumns_InsertsTheNewRows() => base.ExecuteUpsertAsync_EntityWithOnlyKeyColumns_InsertsTheNewRows();

    // Bug #166
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Numbers_RoundTrips() => base.Write_Numbers_RoundTrips();

    // Bug #166
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_Booleans_RoundTrips() => base.Write_Booleans_RoundTrips();

    // Bug #166
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_DateTimes_RoundTrips() => base.Write_DateTimes_RoundTrips();

    // Bug #167
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_ColumnNamesNeedingEscaping_WritesTheRows() => base.Write_ColumnNamesNeedingEscaping_WritesTheRows();

    // Bug #177
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task Write_EmptyList_ReturnsZeroAndRunsNothing() => base.Write_EmptyList_ReturnsZeroAndRunsNothing();
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class SqlServerQueryIntegrationTests(SqlServerDataFixture fixture)
    : QueryIntegrationTestsBase(fixture), IClassFixture<SqlServerDataFixture>
{
    // Bug #173
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteNonQueryAsync_NullParameter_SavesNull() => base.ExecuteNonQueryAsync_NullParameter_SavesNull();
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class SqlServerTransactionIntegrationTests(SqlServerDataFixture fixture)
    : TransactionIntegrationTestsBase(fixture), IClassFixture<SqlServerDataFixture>;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class SqlServerTypeMappingIntegrationTests(SqlServerDataFixture fixture)
    : TypeMappingIntegrationTestsBase(fixture), IClassFixture<SqlServerDataFixture>
{
    // Bug #161
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task MapDbTypeToSqlType_StringWithoutMaxLength_IsAcceptedByTheDatabase() => base.MapDbTypeToSqlType_StringWithoutMaxLength_IsAcceptedByTheDatabase();
}
