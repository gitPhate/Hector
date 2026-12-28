using System;
using System.Globalization;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Hector.Json.Converters;

namespace Hector.Json.Tests.Converters
{
    public class StringToNumberConverterTests
    {
        private static T Read<TConverter, T>(string json)
            where TConverter : StringToNumberConverter<T>, new()
            where T : struct
        {
            Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(json));
            reader.Read();
            return new TConverter().Read(ref reader, typeof(T), new JsonSerializerOptions());
        }

        private static string Write<TConverter, T>(T value)
            where TConverter : StringToNumberConverter<T>, new()
            where T : struct
        {
            JsonSerializerOptions options = new() { Converters = { new TConverter() } };
            return JsonSerializer.Serialize(value, options);
        }

        // Read: Int16

        [Theory]
        [InlineData("42", 42)]
        [InlineData("-7", -7)]
        [InlineData("32767", short.MaxValue)]
        [InlineData("-32768", short.MinValue)]
        [InlineData("\"42\"", 42)]
        [InlineData("\"-7\"", -7)]
        [InlineData("\"32767\"", short.MaxValue)]
        public void Read_Int16_NumberOrNumericString_ReturnsValue(string json, short expected)
        {
            short result = Read<StringToInt16Converter, short>(json);

            result.Should().Be(expected);
        }

        // Read: Int32

        [Theory]
        [InlineData("42", 42)]
        [InlineData("-7", -7)]
        [InlineData("2147483647", int.MaxValue)]
        [InlineData("-2147483648", int.MinValue)]
        [InlineData("\"42\"", 42)]
        [InlineData("\"-7\"", -7)]
        [InlineData("\"2147483647\"", int.MaxValue)]
        public void Read_Int32_NumberOrNumericString_ReturnsValue(string json, int expected)
        {
            int result = Read<StringToInt32Converter, int>(json);

            result.Should().Be(expected);
        }

        // Read: Int64

        [Theory]
        [InlineData("42", 42L)]
        [InlineData("-7", -7L)]
        [InlineData("2147483648", 2147483648L)]
        [InlineData("9223372036854775807", long.MaxValue)]
        [InlineData("-9223372036854775808", long.MinValue)]
        [InlineData("\"42\"", 42L)]
        [InlineData("\"9223372036854775807\"", long.MaxValue)]
        public void Read_Int64_NumberOrNumericString_ReturnsValue(string json, long expected)
        {
            long result = Read<StringToInt64Converter, long>(json);

            result.Should().Be(expected);
        }

        // Read: failure paths

        [Theory]
        [InlineData("\"abc\"")]
        [InlineData("\"\"")]
        [InlineData("\"1,5\"")]
        public void Read_NonNumericString_ThrowsJsonExceptionWithFormatExceptionInner(string json)
        {
            Action act = () => Read<StringToInt32Converter, int>(json);

            act.Should().Throw<JsonException>().WithInnerException<FormatException>();
        }

        [Theory]
        [InlineData("40000")]
        [InlineData("\"40000\"")]
        [InlineData("-40000")]
        public void Read_Int16_ValueOutOfRange_ThrowsJsonExceptionWithOverflowExceptionInner(string json)
        {
            Action act = () => Read<StringToInt16Converter, short>(json);

            act.Should().Throw<JsonException>().WithInnerException<OverflowException>();
        }

        [Theory]
        [InlineData("2147483648")]
        [InlineData("\"2147483648\"")]
        [InlineData("-2147483649")]
        public void Read_Int32_ValueOutOfRange_ThrowsJsonExceptionWithOverflowExceptionInner(string json)
        {
            Action act = () => Read<StringToInt32Converter, int>(json);

            act.Should().Throw<JsonException>().WithInnerException<OverflowException>();
        }

        [Theory]
        [InlineData("\"9223372036854775808\"")]
        [InlineData("\"-9223372036854775809\"")]
        public void Read_Int64_ValueOutOfRange_ThrowsJsonExceptionWithOverflowExceptionInner(string json)
        {
            Action act = () => Read<StringToInt64Converter, long>(json);

            act.Should().Throw<JsonException>().WithInnerException<OverflowException>();
        }

        [Theory]
        [InlineData("1.5")]
        [InlineData("\"1.5\"")]
        [InlineData("-0.25")]
        [InlineData("1e2")]
        public void Read_NonIntegerNumber_ThrowsJsonExceptionWithFormatExceptionInner(string json)
        {
            Action act = () => Read<StringToInt32Converter, int>(json);

            act.Should().Throw<JsonException>().WithInnerException<FormatException>();
        }

        [Theory]
        [InlineData("9223372036854775808")]
        [InlineData("-9223372036854775809")]
        [InlineData("99999999999999999999")]
        public void Read_Int64_NumberTokenOutOfRange_ThrowsJsonExceptionWithOverflowExceptionInner(string json)
        {
            Action act = () => Read<StringToInt64Converter, long>(json);

            act.Should().Throw<JsonException>().WithInnerException<OverflowException>();
        }

        [Theory]
        [InlineData("null")]
        [InlineData("true")]
        [InlineData("false")]
        [InlineData("{}")]
        [InlineData("[1]")]
        public void Read_UnsupportedToken_ThrowsJsonException(string json)
        {
            Action act = () => Read<StringToInt32Converter, int>(json);

            act.Should().Throw<JsonException>();
        }

        // Write

        [Theory]
        [InlineData((short)42, "42")]
        [InlineData((short)-42, "-42")]
        public void Write_Int16_WritesUnquotedNumber(short value, string expected)
        {
            string json = Write<StringToInt16Converter, short>(value);

            json.Should().Be(expected);
        }

        [Theory]
        [InlineData(42, "42")]
        [InlineData(-42, "-42")]
        public void Write_Int32_WritesUnquotedNumber(int value, string expected)
        {
            string json = Write<StringToInt32Converter, int>(value);

            json.Should().Be(expected);
        }

        [Theory]
        [InlineData(9223372036854775807L, "9223372036854775807")]
        [InlineData(-9223372036854775808L, "-9223372036854775808")]
        public void Write_Int64_WritesUnquotedNumber(long value, string expected)
        {
            string json = Write<StringToInt64Converter, long>(value);

            json.Should().Be(expected);
        }

        // Culture independence

        private static void UnderCulture(string cultureName, Action assert)
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

            try
            {
                assert();
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData("sv-SE")]
        [InlineData("fa-IR")]
        public void Read_NegativeNumber_IgnoresCurrentCulture(string cultureName)
        {
            UnderCulture(cultureName, () =>
            {
                foreach (string json in new[] { "-42", "\"-42\"" })
                {
                    Read<StringToInt16Converter, short>(json).Should().Be(-42);
                    Read<StringToInt32Converter, int>(json).Should().Be(-42);
                    Read<StringToInt64Converter, long>(json).Should().Be(-42L);
                }
            });
        }

        [Theory]
        [InlineData("sv-SE")]
        [InlineData("fa-IR")]
        public void Write_NegativeNumber_IgnoresCurrentCulture(string cultureName)
        {
            UnderCulture(cultureName, () =>
            {
                Write<StringToInt16Converter, short>(-42).Should().Be("-42");
                Write<StringToInt32Converter, int>(-42).Should().Be("-42");
                Write<StringToInt64Converter, long>(-42L).Should().Be("-42");
            });
        }
    }
}
