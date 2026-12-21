using System;
using System.Buffers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Hector.Json.Converters;

namespace Hector.Json.Tests.Converters
{
    public class NumberToStringConverterTests
    {
        private static readonly JsonSerializerOptions _options = new() { Converters = { new NumberToStringConverter() } };

        private static string? Read(string json)
        {
            Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(json));
            reader.Read();
            return new NumberToStringConverter().Read(ref reader, typeof(string), _options);
        }

        // Read: number tokens

        [Theory]
        [InlineData("42", "42")]
        [InlineData("0", "0")]
        [InlineData("-7", "-7")]
        [InlineData("2147483647", "2147483647")]
        [InlineData("-2147483648", "-2147483648")]
        public void Read_NumberWithinInt32Range_ReturnsItsText(string json, string expected)
        {
            string? result = Read(json);

            result.Should().Be(expected);
        }

        [Theory]
        [InlineData("2147483648", "2147483648")]
        [InlineData("-2147483649", "-2147483649")]
        [InlineData("9223372036854775807", "9223372036854775807")]
        [InlineData("-9223372036854775808", "-9223372036854775808")]
        public void Read_NumberWithinInt64Range_ReturnsItsText(string json, string expected)
        {
            string? result = Read(json);

            result.Should().Be(expected);
        }

        [Theory]
        [InlineData("12.5", "12.5")]
        [InlineData("-0.001", "-0.001")]
        [InlineData("1e3", "1e3")]
        [InlineData("99999999999999999999", "99999999999999999999")]
        [InlineData("-99999999999999999999", "-99999999999999999999")]
        public void Read_NonIntegerOrOutOfInt64RangeNumber_ReturnsTheNumberAsWritten(string json, string expected)
        {
            string? result = Read(json);

            result.Should().Be(expected);
        }

        [Fact]
        public void Read_NumberSplitAcrossBufferSegments_ReturnsTheNumberAsWritten()
        {
            Segment first = new("12.");
            Segment last = first.Append("5");
            Utf8JsonReader reader = new(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
            reader.Read();

            string? result = new NumberToStringConverter().Read(ref reader, typeof(string), _options);

            result.Should().Be("12.5");
        }

        // Read: string and null tokens

        [Theory]
        [InlineData("\"already a string\"", "already a string")]
        [InlineData("\"42\"", "42")]
        [InlineData("\"\"", "")]
        public void Read_String_ReturnsItUnchanged(string json, string expected)
        {
            string? result = Read(json);

            result.Should().Be(expected);
        }

        [Fact]
        public void Deserialize_JsonNull_ReturnsNull()
        {
            string? result = JsonSerializer.Deserialize<string>("null", _options);

            result.Should().BeNull();
        }

        // Read: failure paths

        [Theory]
        [InlineData("true")]
        [InlineData("false")]
        [InlineData("{}")]
        [InlineData("[1]")]
        public void Read_UnsupportedToken_ThrowsJsonException(string json)
        {
            Action act = () => Read(json);

            act.Should().Throw<JsonException>();
        }

        // Write

        [Fact]
        public void Write_String_WritesQuotedString()
        {
            string json = JsonSerializer.Serialize("42", _options);

            json.Should().Be("\"42\"");
        }

        private sealed class Segment : ReadOnlySequenceSegment<byte>
        {
            public Segment(string text) => Memory = Encoding.UTF8.GetBytes(text);

            public Segment Append(string text)
            {
                Segment next = new(text) { RunningIndex = RunningIndex + Memory.Length };
                Next = next;
                return next;
            }
        }
    }
}
