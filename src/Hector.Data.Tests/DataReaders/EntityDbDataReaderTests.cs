using FluentAssertions;
using Hector.Data.DataReaders;
using Hector.Data.Entities.Attributes;
using Hector.Testing;
using System;
using System.Data;
using System.Linq;

namespace Hector.Data.Tests.DataReaders;

public class EntityDbDataReaderTests
{
    private static EntityDbDataReader<Article> NewReader(params Article[] items) =>
        new(items, x => x.DbType == PropertyDbType.Numeric ? (x.NumericPrecision, x.NumericScale) : (null, null));

    [Fact]
    public void Fields_Entity_AreTheMappedPropertiesInColumnOrder()
    {
        using EntityDbDataReader<Article> reader = NewReader(new Article { Code = "A1", Quantity = 3, Price = 9.5m });
        reader.Read();
        object[] values = new object[reader.FieldCount];

        reader.GetValues(values);

        values.Should().Equal("A1", 3, 9.5m);
    }

    [Theory]
    [InlineData("article_code", 0)]
    [InlineData("Code", 0)]
    [InlineData("Quantity", 1)]
    [InlineData("article_price", 2)]
    [InlineData("Price", 2)]
    public void GetOrdinal_ColumnOrPropertyName_ReturnsTheField(string name, int expected)
    {
        using EntityDbDataReader<Article> reader = NewReader();

        reader.GetOrdinal(name).Should().Be(expected);
    }

    // Bug #149
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void GetOrdinal_UnknownName_ThrowsIndexOutOfRangeException()
    {
        using EntityDbDataReader<Article> reader = NewReader();

        Action act = () => reader.GetOrdinal("Unknown");

        act.Should().Throw<IndexOutOfRangeException>();
    }

    [Fact]
    public void GetSchemaTable_Entity_DescribesEachColumn()
    {
        using EntityDbDataReader<Article> reader = NewReader();

        DataTable schema = reader.GetSchemaTable();

        var columns =
            schema
                .Rows
                .Cast<DataRow>()
                .Select(x => new
                {
                    Name = (string)x["ColumnName"],
                    Ordinal = (int)x["ColumnOrdinal"],
                    Type = (Type)x["DataType"],
                    IsNullable = (bool)x["AllowDBNull"],
                    IsKey = (bool)x["IsKey"],
                    Size = (int)x["ColumnSize"],
                    Precision = x["NumericPrecision"] as int?,
                    Scale = x["NumericScale"] as int?
                });

        columns.Should().BeEquivalentTo(
        [
            new { Name = "Code", Ordinal = 0, Type = typeof(string), IsNullable = false, IsKey = true, Size = 10, Precision = (int?)null, Scale = (int?)null },
            new { Name = "Quantity", Ordinal = 1, Type = typeof(int), IsNullable = false, IsKey = false, Size = -1, Precision = (int?)null, Scale = (int?)null },
            new { Name = "Price", Ordinal = 2, Type = typeof(decimal?), IsNullable = true, IsKey = false, Size = -1, Precision = (int?)12, Scale = (int?)3 }
        ], o => o.WithStrictOrdering());
    }
}
