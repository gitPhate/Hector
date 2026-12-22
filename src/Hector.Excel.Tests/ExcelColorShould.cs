using System;
using System.Drawing;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelColorShould
{
    [Theory]
    [InlineData("#1A2B3C")]
    [InlineData("1A2B3C")]
    [InlineData("#1a2b3c")]
    [InlineData("1a2b3c")]
    public void FromHex_SixHexDigits_ReturnsOpaqueColor(string hex) =>
        ExcelColor.FromHex(hex).Should().Be(Color.FromArgb(0x1A, 0x2B, 0x3C));

    [Fact]
    public void FromHex_Null_Throws()
    {
        Action parsing = () => ExcelColor.FromHex(null!);

        parsing.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("hex");
    }

    [Theory]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#12345G")]
    [InlineData("#12 456")]
    public void FromHex_NotSixHexDigits_Throws(string hex)
    {
        Action parsing = () => ExcelColor.FromHex(hex);

        parsing.Should().Throw<FormatException>();
    }
}
