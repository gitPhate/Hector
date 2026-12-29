using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;

namespace Hector.Data.Oracle.Tests;

public class OracleAsyncDaoHelperTests
{
    private readonly OracleAsyncDaoHelper _helper = new(false);

    [Theory]
    [InlineData(PropertyDbType.Byte, 3, 0)]
    [InlineData(PropertyDbType.Short, 5, 0)]
    [InlineData(PropertyDbType.Integer, 10, 0)]
    [InlineData(PropertyDbType.Long, 20, 0)]
    [InlineData(PropertyDbType.Float, 15, 4)]
    [InlineData(PropertyDbType.Double, 20, 6)]
    [InlineData(PropertyDbType.Decimal, 30, 8)]
    [InlineData(PropertyDbType.Numeric, 12, 4)]
    [InlineData(PropertyDbType.String, null, null)]
    public void GetNumericPrecision_DbType_ReturnsPrecisionAndScale(PropertyDbType dbType, int? precision, int? scale)
    {
        EntityPropertyInfo column = new(null!, dbType, typeof(object), "c", "c", 0, true, false, -1, 12, 4);

        _helper.GetNumericPrecision(column).Should().Be((precision, scale));
    }

    [Theory]
    [InlineData("name", "\"name\"")]
    [InlineData("\"name\"", "\"name\"")]
    [InlineData("Order Details", "\"Order Details\"")]
    [InlineData(null, "")]
    public void EscapeValue_Name_IsQuoted(string? value, string expected) =>
        _helper.EscapeValue(value).Should().Be(expected);

    [Fact]
    public void EscapeValue_IgnoreEscape_ReturnsTheName() =>
        new OracleAsyncDaoHelper(true).EscapeValue("name").Should().Be("name");
}
