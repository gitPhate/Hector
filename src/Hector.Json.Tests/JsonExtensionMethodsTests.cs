using System;
using System.Text.Json;
using FluentAssertions;

namespace Hector.Json.Tests
{
    public class JsonExtensionMethodsTests
    {
        private sealed class Person
        {
            public string? FirstName { get; set; }
            public int Age { get; set; }
        }

        private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

        // ToJson

        [Fact]
        public void ToJson_Null_ReturnsEmptyString()
        {
            object? item = null;

            string result = item.ToJson();

            result.Should().BeEmpty();
        }

        [Fact]
        public void ToJson_NullThenFromJson_ReturnsDefault()
        {
            object? item = null;

            Person? result = item.ToJson().FromJson<Person>();

            result.Should().BeNull();
        }

        [Fact]
        public void ToJson_Object_KeepsPropertyNameCasing()
        {
            string result = new Person { FirstName = "Ada", Age = 36 }.ToJson();

            result.Should().Be("""{"FirstName":"Ada","Age":36}""");
        }

        [Fact]
        public void ToJson_IndentTrue_WritesIndentedJson()
        {
            string result = new Person { FirstName = "Ada", Age = 36 }.ToJson(indent: true);

            result.Should().Be("{" + Environment.NewLine + "  \"FirstName\": \"Ada\"," + Environment.NewLine + "  \"Age\": 36" + Environment.NewLine + "}");
        }

        [Fact]
        public void ToJson_IndentFalse_WritesSingleLine()
        {
            string result = new Person { FirstName = "Ada", Age = 36 }.ToJson(indent: false);

            result.Should().NotContain("\n").And.NotContain("\r");
        }

        // FromJson

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t\r\n")]
        public void FromJson_NullEmptyOrWhitespace_ReturnsDefault(string? json)
        {
            Person? result = json.FromJson<Person>();

            result.Should().BeNull();
        }

        [Fact]
        public void FromJson_NullOrBlank_ValueType_ReturnsDefault()
        {
            int result = "".FromJson<int>();

            result.Should().Be(0);
        }

        [Fact]
        public void FromJson_PropertyNamesWithDifferentCasing_MatchesCaseInsensitively()
        {
            Person? result = """{"firstname":"Ada","AGE":36}""".FromJson<Person>();

            result.Should().BeEquivalentTo(new Person { FirstName = "Ada", Age = 36 });
        }

        [Fact]
        public void FromJson_NumberWrittenAsString_IsAccepted()
        {
            Person? result = """{"FirstName":"Ada","Age":"36"}""".FromJson<Person>();

            result.Should().BeEquivalentTo(new Person { FirstName = "Ada", Age = 36 });
        }

        [Theory]
        [InlineData("{")]
        [InlineData("not json")]
        [InlineData("""{"FirstName":}""")]
        public void FromJson_InvalidJson_ThrowsJsonException(string json)
        {
            Action act = () => json.FromJson<Person>();

            act.Should().Throw<JsonException>();
        }

        // GetRawValue

        [Fact]
        public void GetRawValue_Number_ReturnsDouble()
        {
            object? result = Parse("12.5").GetRawValue();

            result.Should().BeOfType<double>().And.Be(12.5);
        }

        [Fact]
        public void GetRawValue_String_ReturnsString()
        {
            object? result = Parse("\"lol\"").GetRawValue();

            result.Should().BeOfType<string>().And.Be("lol");
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("false", false)]
        public void GetRawValue_Boolean_ReturnsBool(string json, bool expected)
        {
            object? result = Parse(json).GetRawValue();

            result.Should().BeOfType<bool>().And.Be(expected);
        }

        [Fact]
        public void GetRawValue_Null_ReturnsNull()
        {
            object? result = Parse("null").GetRawValue();

            result.Should().BeNull();
        }

        [Fact]
        public void GetRawValue_UndefinedElement_ReturnsNull()
        {
            object? result = default(JsonElement).GetRawValue();

            result.Should().BeNull();
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("[1]")]
        public void GetRawValue_ObjectOrArray_ThrowsInvalidCastException(string json)
        {
            JsonElement element = Parse(json);

            Action act = () => element.GetRawValue();

            act.Should().Throw<InvalidCastException>();
        }

        [Fact]
        public void GetRawValue_IntegerAbove2Pow53_LosesPrecision()
        {
            // Documented limit: numbers are returned as double.
            object? result = Parse("9007199254740993").GetRawValue();

            result.Should().BeOfType<double>().And.Be(9007199254740992d);
        }
    }
}
