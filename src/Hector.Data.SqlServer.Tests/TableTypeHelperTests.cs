using FluentAssertions;
using Hector.Data.Entities;
using Hector.Testing;
using System;

namespace Hector.Data.SqlServer.Tests;

public class TableTypeHelperTests
{
    // No statement runs: the definition needs only the helper of the DAO
    private readonly TableTypeHelper _helper = new(AsyncDaoFactory.CreateAsyncDao(SqlServerAsyncDao.ProviderName, "unused", "dbo"));

    private string Definition<T>() where T : IBaseEntity => _helper.CreateTableTypeSqlDefinition<T>();

    private static string[] Lines(string definition) =>
        definition.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void CreateTableTypeSqlDefinition_Entity_DeclaresColumnsSizesAndNullability() =>
        Lines(Definition<PlainRow>())[1..]
            .Should()
            .Equal("[Id] INT not null,", "[Name] NVARCHAR(20) null", ")");

    [Fact]
    public void CreateTableTypeSqlDefinition_GenericOverload_ReturnsTheDefinition() =>
        _helper.CreateTableTypeSqlDefinition<PlainRow>().Should().Contain("[T_Plain]");

    [Fact]
    public void CreateTableTypeSqlDefinition_GenericEntityDefinition_ReturnsTheDefinition() =>
        _helper.CreateTableTypeSqlDefinition(new EntityDefinition<PlainRow>()).Should().Contain("[T_Plain]");

    [Fact]
    public void CreateTableTypeSqlDefinition_DeclarationOrderDifferingFromColumnOrder_FollowsColumnOrder() =>
        Lines(Definition<UnorderedRow>())[1..]
            .Should()
            .Equal("[Id] INT not null,", "[Name] NVARCHAR(20) null", ")");

    [Fact]
    public void CreateTableTypeSqlDefinition_Entity_CreatesTheTypeInTheSchemaOfTheOptions() =>
        Lines(Definition<PlainRow>())[0]
            .Should()
            .MatchRegex(@"^create type \[?dbo\]?\.\[T_Plain\] as table \($");

    // Bug #161
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void CreateTableTypeSqlDefinition_StringWithoutMaxLength_IsNvarcharMax() =>
        Definition<UnboundedRow>().Should().Contain("[Text] NVARCHAR(MAX) null");
}
