using Hector.Data.Tests.Shared;
using Hector.Testing;
using System.Threading.Tasks;

namespace Hector.Data.PostgreSQL.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class PostgreSQLBulkCopyIntegrationTests(PostgreSQLDataFixture fixture)
    : BulkCopyIntegrationTestsBase(fixture), IClassFixture<PostgreSQLDataFixture>;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class PostgreSQLUpsertIntegrationTests(PostgreSQLDataFixture fixture)
    : UpsertIntegrationTestsBase(fixture), IClassFixture<PostgreSQLDataFixture>;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class PostgreSQLQueryIntegrationTests(PostgreSQLDataFixture fixture)
    : QueryIntegrationTestsBase(fixture), IClassFixture<PostgreSQLDataFixture>
{
    // Bug #173
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteNonQueryAsync_NullParameter_SavesNull() => base.ExecuteNonQueryAsync_NullParameter_SavesNull();

    // Bug #176
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public override Task ExecuteNonQueryAsync_DateTimeOfUnspecifiedKind_SavesItUnchanged() => base.ExecuteNonQueryAsync_DateTimeOfUnspecifiedKind_SavesItUnchanged();
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class PostgreSQLTransactionIntegrationTests(PostgreSQLDataFixture fixture)
    : TransactionIntegrationTestsBase(fixture), IClassFixture<PostgreSQLDataFixture>;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class PostgreSQLTypeMappingIntegrationTests(PostgreSQLDataFixture fixture)
    : TypeMappingIntegrationTestsBase(fixture), IClassFixture<PostgreSQLDataFixture>;
