using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;
using System.Linq;

namespace Hector.Data.Tests.Entities;

public class EntityHelperTests
{
    public class CompositeKey : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "second", IsPrimaryKey = true, ColumnOrder = 2)]
        public int Second { get; set; }

        [EntityPropertyInfo(IsPrimaryKey = true, ColumnOrder = 1)]
        public int First { get; set; }
    }

    [EntityInfo(TableName = "abstract_entity")]
    public abstract class AbstractEntity : IBaseEntity
    {
    }

    public class NotAnEntity
    {
    }

    [Fact]
    public void GetEntityPropertyInfoList_Entity_ReturnsOnlyAttributedPropertiesWithColumnNames()
    {
        EntityPropertyInfo[] result = EntityHelper.GetEntityPropertyInfoList<Article>();

        result
            .Select(x => (x.PropertyName, x.ColumnName))
            .Should().BeEquivalentTo(
            [
                ("Code", "article_code"),
                ("Quantity", "Quantity"),
                ("Price", "article_price")
            ]);
    }

    [Fact]
    public void GetPrimaryKeyFields_CompositeKey_ReturnsColumnNamesInColumnOrder() =>
        typeof(CompositeKey).GetPrimaryKeyFields().Should().Equal("First", "second");

    [Fact]
    public void GetEntityTableName_EntityWithInfo_ReturnsTheTableName() =>
        EntityHelper.GetEntityTableName<Person>().Should().Be("person");

    [Fact]
    public void GetEntityTableName_MissingInfoNotThrowing_ReturnsEmptyString() =>
        EntityHelper.GetEntityTableName<CompositeKey>(throwIfNotFound: false).Should().BeEmpty();

    [Fact]
    public void GetEntityPropertyInfoList_TypeThatIsNotAnEntity_ThrowsNotSupportedException()
    {
        Action act = () => EntityHelper.GetEntityPropertyInfoList(typeof(NotAnEntity));

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void GetAllEntityTypesInAssemblyList_Assembly_ReturnsConcreteTypesWithEntityInfo()
    {
        var result = new[] { typeof(EntityHelperTests).Assembly }.GetAllEntityTypesInAssemblyList();

        result.Should().BeEquivalentTo([typeof(Person), typeof(Article)]);
    }

    [Fact]
    public void GetAllEntityTypesInAssemblyList_Predicate_FiltersTheTypes()
    {
        var result = new[] { typeof(EntityHelperTests).Assembly }.GetAllEntityTypesInAssemblyList((_, info) => info.TableName == "article");

        result.Should().Equal(typeof(Article));
    }
}
