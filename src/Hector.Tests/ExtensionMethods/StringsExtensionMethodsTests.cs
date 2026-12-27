using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class StringsExtensionMethodsTests
    {
        [Theory]
        [InlineData(null, true)]
        [InlineData("", true)]
        [InlineData("   ", true)]
        [InlineData("a", false)]
        [InlineData(" a ", false)]
        public void IsNullOrBlankString_Input_ReturnsExpected(string? s, bool expected)
        {
            s.IsNullOrBlankString().Should().Be(expected);
            s.IsNotNullAndNotBlank().Should().Be(!expected);
        }

        [Fact]
        public void StringJoin_Values_JoinsWithSeparator()
        {
            new[] { "hector", "is", "cool" }.StringJoin(" ").Should().Be("hector is cool");
            new[] { 1, 2, 3 }.StringJoin(",").Should().Be("1,2,3");
            Array.Empty<string>().StringJoin(",").Should().BeEmpty();
        }

        [Fact]
        public void Shuffle_Text_KeepsSameCharacters()
        {
            const string s = "hector is cool";

            string shuffled = s.Shuffle();

            shuffled.OrderBy(c => c).Should().Equal(s.OrderBy(c => c));
        }

        [Fact]
        public void Shuffle_EmptyText_ReturnsEmpty()
        {
            string.Empty.Shuffle().Should().BeEmpty();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void ToNullIfBlank_NullOrBlank_ReturnsNull(string? s)
        {
            s.ToNullIfBlank().Should().BeNull();
        }

        [Fact]
        public void ToNullIfBlank_Text_ReturnsSameText()
        {
            " hector ".ToNullIfBlank().Should().Be(" hector ");
        }

        [Fact]
        public void ToHexString_Bytes_ReturnsLowerCaseByDefault()
        {
            new byte[] { 0x00, 0xAB, 0xFF }.ToHexString().Should().Be("00abff");
        }

        [Fact]
        public void ToHexString_ToLowerFalse_ReturnsUpperCase()
        {
            new byte[] { 0x00, 0xAB, 0xFF }.ToHexString(toLower: false).Should().Be("00ABFF");
        }

        [Fact]
        public void ToHexString_EmptyBytes_ReturnsEmpty()
        {
            Array.Empty<byte>().ToHexString().Should().BeEmpty();
        }

        [Theory]
        [InlineData("test", 1, 2, "es")]
        [InlineData("test", 0, 4, "test")]
        [InlineData("test", 3, 2, "t")]
        [InlineData("test", 2, 100, "st")]
        [InlineData("hello", 1, int.MaxValue, "ello")]
        [InlineData("test", -5, 2, "te")]
        [InlineData("test", 1, 0, "")]
        [InlineData("test", 1, -1, "")]
        [InlineData("test", 8, 3, "")]
        [InlineData("test", 4, 2, "")]
        [InlineData("", 1, 2, "")]
        [InlineData(null, 1, 2, "")]
        public void SafeSubstring_Arguments_ReturnsClampedSubstring(string? s, int startPos, int len, string expected)
        {
            s.SafeSubstring(startPos, len).Should().Be(expected);
        }

        [Theory]
        [InlineData("123", typeof(byte), (byte)123)]
        [InlineData("  -123.45  ", typeof(decimal), -123.45)]
        [InlineData("-9999.99", typeof(double), -9999.99)]
        [InlineData("123", typeof(short), (short)123)]
        [InlineData("123", typeof(int), 123)]
        [InlineData("123", typeof(long), 123L)]
        [InlineData("123", typeof(sbyte), (sbyte)123)]
        [InlineData("-9999.99", typeof(float), -9999.99f)]
        [InlineData("123", typeof(ushort), (ushort)123)]
        [InlineData("123", typeof(uint), 123U)]
        [InlineData("123", typeof(ulong), 123UL)]
        [InlineData("(123.45)", typeof(decimal), -123.45)]
        [InlineData("\u00a4123.45", typeof(decimal), 123.45)]
        [InlineData("1.5e3", typeof(double), 1500d)]
        [InlineData("15", typeof(int?), 15)]
        [InlineData("123", typeof(byte?), (byte)123)]
        [InlineData("-9999.99", typeof(double?), -9999.99)]
        public void ToNumber_ValidInput_ReturnsParsedValue(string input, Type type, object expected)
        {
            object? result = input.ToNumber(type);

            Type numericType = Nullable.GetUnderlyingType(type) ?? type;
            result.Should().BeOfType(numericType).And.Be(Convert.ChangeType(expected, numericType, CultureInfo.InvariantCulture));
        }

        [Theory]
        [InlineData("abc", typeof(byte))]
        [InlineData("256", typeof(byte))]
        [InlineData("abc", typeof(decimal))]
        [InlineData("abc", typeof(double))]
        [InlineData("abc", typeof(short))]
        [InlineData("abc", typeof(int))]
        [InlineData("abc", typeof(long))]
        [InlineData("abc", typeof(sbyte))]
        [InlineData("abc", typeof(float))]
        [InlineData("abc", typeof(ushort))]
        [InlineData("abc", typeof(uint))]
        [InlineData("abc", typeof(ulong))]
        [InlineData("1,5", typeof(double))]
        [InlineData("1,234.56", typeof(double))]
        [InlineData("123", typeof(string))]
        [InlineData("abc", typeof(int?))]
        [InlineData("256", typeof(byte?))]
        [InlineData("", typeof(int?))]
        [InlineData("1", typeof(DayOfWeek))]
        [InlineData("abc", typeof(DayOfWeek))]
        [InlineData("1", typeof(DayOfWeek?))]
        [InlineData("abc", typeof(DayOfWeek?))]
        [InlineData("", typeof(int))]
        [InlineData(null, typeof(int))]
        public void ToNumber_InvalidOrMissingInput_ReturnsNull(string? input, Type type)
        {
            input.ToNumber(type).Should().BeNull();
        }

        [Fact]
        public void ToNumber_Generic_ReturnsTypedNullable()
        {
            "42".ToNumber<int>().Should().Be(42);
            "abc".ToNumber<int>().Should().BeNull();
            "1,5".ToNumber<double>().Should().BeNull();
        }

        [Fact]
        public void ToNumber_AnyNumberStyles_AcceptsThousandsSeparator()
        {
            "1,234.56".ToNumber<double>(numberStyles: NumberStyles.Any).Should().Be(1234.56);
        }

        [Fact]
        public void ToNumber_CustomFormatProvider_UsesItsCulture()
        {
            "1,5".ToNumber<double>(new CultureInfo("it-IT")).Should().Be(1.5);
        }

        [Fact]
        public void ToNumber_CustomNumberStyles_RejectsInputOutsideTheStyle()
        {
            "1,234".ToNumber<int>(numberStyles: NumberStyles.Integer).Should().BeNull();
        }

        [Fact]
        public async Task WriteStreamAsync_Text_WritesTextAndRewindsStream()
        {
            using MemoryStream ms = new();

            await "hector è cool".WriteStreamAsync(ms);

            ms.Position.Should().Be(0);
            using StreamReader reader = new(ms, Encoding.UTF8, leaveOpen: true);
            reader.ReadToEnd().Should().Be("hector è cool");
        }

        [Fact]
        public async Task WriteStreamAsync_DefaultEncoding_WritesUtf8WithoutBom()
        {
            using MemoryStream ms = new();

            await "{}".WriteStreamAsync(ms);

            ms.ToArray().Should().Equal(0x7B, 0x7D);
        }

        [Fact]
        public async Task WriteStreamAsync_Utf8Encoding_WritesBom()
        {
            using MemoryStream ms = new();

            await "{}".WriteStreamAsync(ms, Encoding.UTF8);

            ms.ToArray().Should().Equal(0xEF, 0xBB, 0xBF, 0x7B, 0x7D);
        }

        [Fact]
        public async Task WriteStreamAsync_NonSeekableStream_WritesText()
        {
            using NonSeekableStream stream = new();

            await "{}".WriteStreamAsync(stream);

            stream.ToArray().Should().Equal(0x7B, 0x7D);
        }

        [Fact]
        public async Task WriteStreamAsync_CustomEncoding_UsesIt()
        {
            using MemoryStream ms = new();

            await "è".WriteStreamAsync(ms, Encoding.Latin1);

            ms.ToArray().Should().Equal(0xE8);
        }

        [Fact]
        public async Task WriteStreamAsync_Text_LeavesStreamOpen()
        {
            using MemoryStream ms = new();

            await "hector".WriteStreamAsync(ms);

            ms.CanRead.Should().BeTrue();
        }

        [Theory]
        [InlineData("hector is cool", "HECTOR", true)]
        [InlineData("hector is cool", "missing", false)]
        public void ContainsIgnoreCase_Token_ReturnsExpected(string s, string token, bool expected)
        {
            s.ContainsIgnoreCase(token).Should().Be(expected);
        }

        private sealed class NonSeekableStream : MemoryStream
        {
            public override bool CanSeek => false;

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }
}
