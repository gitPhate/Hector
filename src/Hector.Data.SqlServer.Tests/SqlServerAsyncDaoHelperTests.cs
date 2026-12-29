using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;

namespace Hector.Data.SqlServer.Tests;

public class SqlServerAsyncDaoHelperTests
{
    private readonly SqlServerAsyncDaoHelper _helper = new(false);

    [Theory]
    [InlineData(PropertyDbType.Float, 7, 255)]
    [InlineData(PropertyDbType.Double, 15, 255)]
    [InlineData(PropertyDbType.Decimal, 18, 5)]
    [InlineData(PropertyDbType.Numeric, 12, 4)]
    [InlineData(PropertyDbType.Integer, null, null)]
    public void GetNumericPrecision_DbType_ReturnsPrecisionAndScale(PropertyDbType dbType, int? precision, int? scale)
    {
        EntityPropertyInfo column = new(null!, dbType, typeof(object), "c", "c", 0, true, false, -1, 12, 4);

        _helper.GetNumericPrecision(column).Should().Be((precision, scale));
    }

    [Theory]
    [InlineData("name", "[name]")]
    [InlineData("[name]", "[name]")]
    [InlineData("Order Details", "[Order Details]")]
    [InlineData(null, "")]
    public void EscapeValue_Name_IsBracketed(string? value, string expected) =>
        _helper.EscapeValue(value).Should().Be(expected);

    [Fact]
    public void EscapeValue_IgnoreEscape_ReturnsTheName() =>
        new SqlServerAsyncDaoHelper(true).EscapeValue("name").Should().Be("name");
}
