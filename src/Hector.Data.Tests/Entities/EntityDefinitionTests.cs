using FluentAssertions;
using Hector.Data.Entities;
using System;
using System.Linq;

namespace Hector.Data.Tests.Entities;

public class EntityDefinitionTests
{
    [Fact]
    public void Constructor_Entity_DescribesTableColumnsAndKey()
    {
        EntityDefinition<Article> definition = new();

        definition.Type.Should().Be(typeof(Article));
        definition.TableName.Should().Be("article");
        definition.PrimaryKeyFields.Should().Equal("article_code");
        definition.PropertyInfoList.Select(x => x.ColumnName).Should().BeEquivalentTo(["article_code", "Quantity", "article_price"]);
    }

    [Fact]
    public void Constructor_TypeThatIsNotAnEntity_ThrowsNotSupportedException()
    {
        Action act = () => _ = new EntityDefinition(typeof(string));

        act.Should().Throw<NotSupportedException>();
    }
}
