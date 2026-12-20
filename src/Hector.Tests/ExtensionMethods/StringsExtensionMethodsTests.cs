using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class StringsExtensionMethodsTests
    {
        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public void IsNullOrBlankString_NullOrEmpty_ReturnsTrue(string? s)
        {
            s.IsNullOrBlankString().Should().BeTrue();
        }

        [Theory]
        [InlineData("a")]
        public void IsNullOrBlankString_Text_ReturnsFalse(string s)
        {
            s.IsNullOrBlankString().Should().BeFalse();
        }

        [Theory]
        [InlineData("a")]
        public void IsNotNullAndNotBlank_Text_ReturnsTrue(string s)
        {
            s.IsNotNullAndNotBlank().Should().BeTrue();
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public void IsNotNullAndNotBlank_NullOrEmpty_ReturnsFalse(string? s)
        {
            s.IsNotNullAndNotBlank().Should().BeFalse();
        }

        [Fact]
        public void StringJoin_Values_JoinsWithSeparator()
        {
            string[] values = ["hector", "is", "cool"];
            values.StringJoin(" ").Should().Be("hector is cool");
        }

        [Fact]
        public void Shuffle_Text_ChangesOrder()
        {
            string s = "hector is cool";
            s.Shuffle().Should().NotBe(s);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public void ToNullIfBlank_NullOrEmpty_ReturnsNull(string? s)
        {
            s.ToNullIfBlank().Should().Be(null);
        }

        [Theory]
        [InlineData("", 1, 2)]
        [InlineData(null, 1, 2)]
        [InlineData("test", 1, -1)]
        [InlineData("test", 8, 3)]
        [InlineData("test", 3, 2)]
        public void SafeSubstring_OutOfRangeArguments_ReturnsNonNull(string? s, int startPos, int len)
        {
            s.SafeSubstring(startPos, len).Should().NotBeNull();
        }

        [Theory]
        [InlineData("123", typeof(byte), (byte)123)]
        [InlineData("abc", typeof(byte), null)] // Invalid format
        [InlineData("  -123.45  ", typeof(decimal), -123.45)] // Whitespace
        [InlineData("abc", typeof(decimal), null)] // Invalid format
        [InlineData("-9999.99", typeof(double), -9999.99)]
        [InlineData("abc", typeof(double), null)] // Invalid format
        [InlineData("123", typeof(short), (short)123)]
        [InlineData("abc", typeof(short), null)] // Invalid format
        [InlineData("123", typeof(int), 123)]
        [InlineData("abc", typeof(int), null)] // Invalid format
        [InlineData("123", typeof(long), 123L)]
        [InlineData("abc", typeof(long), null)] // Invalid format
        [InlineData("123", typeof(sbyte), (byte)123)]
        [InlineData("abc", typeof(sbyte), null)] // Invalid format
        [InlineData("-9999.99", typeof(float), -9999.99f)]
        [InlineData("abc", typeof(float), null)] // Invalid format
        [InlineData("123", typeof(ushort), (ushort)123)]
        [InlineData("abc", typeof(ushort), null)] // Invalid format
        [InlineData("123", typeof(uint), 123U)]
        [InlineData("abc", typeof(uint), null)] // Invalid format
        [InlineData("123", typeof(ulong), 123UL)]
        [InlineData("abc", typeof(ulong), null)] // Invalid format
        [InlineData("123", typeof(string), null)] // Non-numeric type
        [InlineData("1,234.56", typeof(double), 1234.56)] // Thousands separator in US culture
        [InlineData("(123.45)", typeof(decimal), -123.45)] // Parentheses for negative
        public void ToNumber_InputAndType_ReturnsParsedValueOrNull(string input, Type type, object? expected, IFormatProvider? formatProvider = null)
        {
            input.ToNumber(type, formatProvider).Should().Be(expected);
        }

        [Fact]
        public async Task WriteStreamAsync_Text_WritesBytesToStream()
        {
            const string s = "hector is cool";
            using MemoryStream ms = new();
            await s.WriteStreamAsync(ms);
            ms.Length.Should().BeGreaterThan(0);
        }

        [Fact]
        public void ContainsIgnoreCase_DifferentCase_ReturnsTrue()
        {
            const string s = "hector is cool";
            s.ContainsIgnoreCase("HECTOR").Should().BeTrue();
        }
    }
}
