using FluentAssertions;
using Hector.Data.Entities;
using Hector.Testing;
using System;

namespace Hector.Data.SqlServer.Tests;

public class TableTypeHelperTests
{
    // No statement runs: the definition needs only the helper of the DAO
    private readonly TableTypeHelper _helper = new(AsyncDaoFactory.CreateAsyncDao(SqlServerAsyncDao.ProviderName, "unused", "dbo"));

    // The static type picks the non generic overload: the generic ones recurse
    private string Definition<T>() where T : IBaseEntity
    {
        EntityDefinition definition = new(typeof(T));
        return _helper.CreateTableTypeSqlDefinition(definition);
    }

    private static string[] Lines(string definition) =>
        definition.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void CreateTableTypeSqlDefinition_Entity_DeclaresColumnsSizesAndNullability() =>
        Lines(Definition<PlainRow>())[1..]
            .Should()
            .Equal("[Id] INT not null,", "[Name] NVARCHAR(20) null", ")");

    // Bug #178
    [Fact(Skip = "Stack overflow, it would kill the test process: https://github.com/gitPhate/Hector/issues/178")]
    public void CreateTableTypeSqlDefinition_GenericOverload_ReturnsTheDefinition() =>
        _helper.CreateTableTypeSqlDefinition<PlainRow>().Should().Contain("[T_Plain]");

    // Bug #162
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void CreateTableTypeSqlDefinition_DeclarationOrderDifferingFromColumnOrder_FollowsColumnOrder() =>
        Lines(Definition<UnorderedRow>())[1..]
            .Should()
            .Equal("[Id] INT not null,", "[Name] NVARCHAR(20) null", ")");

    // Bug #163
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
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
