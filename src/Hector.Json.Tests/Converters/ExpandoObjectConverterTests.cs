using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Text.Json;
using FluentAssertions;
using Hector.Json.Converters;

namespace Hector.Json.Tests.Converters
{
    public class ExpandoObjectConverterTests
    {
        private sealed class Holder
        {
            public object? Value { get; set; }
        }

        private sealed class Point
        {
            public int X { get; set; }
            public int Y { get; set; }
        }

        private static JsonSerializerOptions CreateOptions(ExpandoObjectConverter? converter = null) =>
            new() { Converters = { converter ?? new ExpandoObjectConverter() } };

        private static object? Read(string json, ExpandoObjectConverter? converter = null) =>
            JsonSerializer.Deserialize<object>(json, CreateOptions(converter));

        private static string Write(object? value) =>
            JsonSerializer.Serialize(new Holder { Value = value }, CreateOptions());

        // Constructor

        [Fact]
        public void Constructor_Parameterless_UsesDefaultFormats()
        {
            ExpandoObjectConverter converter = new();

            converter.FloatFormat.Should().Be(FloatFormat.Double);
            converter.UnknownNumberFormat.Should().Be(UnknownNumberFormat.Error);
            converter.ObjectFormat.Should().Be(ObjectFormat.Expando);
        }

        // Write

        [Fact]
        public void Write_PlainObject_WritesEmptyJsonObject()
        {
            string json = Write(new object());

            json.Should().Be("""{"Value":{}}""");
        }

        [Fact]
        public void Write_Int_WritesNumber()
        {
            string json = Write(42);

            json.Should().Be("""{"Value":42}""");
        }

        [Fact]
        public void Write_String_WritesQuotedString()
        {
            string json = Write("lol");

            json.Should().Be("""{"Value":"lol"}""");
        }

        [Fact]
        public void Write_ClassInstance_WritesItsRuntimeTypeProperties()
        {
            string json = Write(new Point { X = 1, Y = 2 });

            json.Should().Be("""{"Value":{"X":1,"Y":2}}""");
        }

        [Fact]
        public void Write_ExpandoObject_WritesItsProperties()
        {
            dynamic expando = new ExpandoObject();
            expando.Prop1 = 1;
            expando.Prop2 = "lol";

            string json = Write((object)expando);

            json.Should().Be("""{"Value":{"Prop1":1,"Prop2":"lol"}}""");
        }

        // Read: scalars

        [Fact]
        public void Read_Null_ReturnsNull()
        {
            object? result = Read("null");

            result.Should().BeNull();
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("false", false)]
        public void Read_Boolean_ReturnsBool(string json, bool expected)
        {
            object? result = Read(json);

            result.Should().BeOfType<bool>().And.Be(expected);
        }

        [Fact]
        public void Read_PlainString_ReturnsString()
        {
            object? result = Read("\"This is a sample string\"");

            result.Should().BeOfType<string>().And.Be("This is a sample string");
        }

        [Fact]
        public void Read_EmptyString_ReturnsEmptyString()
        {
            object? result = Read("\"\"");

            result.Should().BeOfType<string>().And.Be(string.Empty);
        }

        [Theory]
        [InlineData("abcd")]
        [InlineData("true")]
        [InlineData("name")]
        [InlineData("SGVsbG8gV29ybGQh")]
        [InlineData("d3b07384d9a64f98b56b678ab1f8f7cd")]
        public void Read_Base64LookingString_ReturnsString(string value)
        {
            object? result = Read($"\"{value}\"");

            result.Should().BeOfType<string>().And.Be(value);
        }

        [Theory]
        [InlineData("2025-01-14T12:34:56Z", DateTimeKind.Utc)]
        [InlineData("2025-01-14T12:34:56", DateTimeKind.Unspecified)]
        public void Read_DateStringWithoutNumericOffset_ReturnsDateTime(string value, DateTimeKind expectedKind)
        {
            object? result = Read($"\"{value}\"");

            DateTime date = result.Should().BeOfType<DateTime>().Subject;
            date.Should().Be(new DateTime(2025, 1, 14, 12, 34, 56));
            date.Kind.Should().Be(expectedKind);
        }

        [Theory]
        [InlineData("2025-01-14T12:34:56+05:00", 300)]
        [InlineData("2025-01-14T12:34:56+01:00", 60)]
        [InlineData("2025-01-14T12:34:56+00:00", 0)]
        [InlineData("2025-01-14T12:34:56-03:30", -210)]
        public void Read_DateStringWithNumericOffset_ReturnsDateTimeOffsetAsWritten(string value, int offsetMinutes)
        {
            object? result = Read($"\"{value}\"");

            result.Should().BeOfType<DateTimeOffset>()
                .Which.Should().BeExactly(new DateTimeOffset(2025, 1, 14, 12, 34, 56, TimeSpan.FromMinutes(offsetMinutes)));
        }

        [Fact]
        public void Write_DateStringWithNumericOffset_RoundTripsTheOffset()
        {
            object? value = Read("\"2025-01-14T12:34:56+05:00\"");

            string json = JsonSerializer.Serialize(value, CreateOptions());

            json.Should().Be("\"2025-01-14T12:34:56+05:00\"");
        }

        [Fact]
        public void Read_GuidString_ReturnsGuid()
        {
            object? result = Read("\"d3b07384-d9a6-4f98-b56b-678ab1f8f7cd\"");

            result.Should().BeOfType<Guid>().And.Be(Guid.Parse("d3b07384-d9a6-4f98-b56b-678ab1f8f7cd"));
        }

        // Read: numbers

        [Theory]
        [InlineData("12345", 12345)]
        [InlineData("-12345", -12345)]
        [InlineData("2147483647", int.MaxValue)]
        public void Read_IntegerWithinInt32Range_ReturnsInt(string json, int expected)
        {
            object? result = Read(json);

            result.Should().BeOfType<int>().And.Be(expected);
        }

        [Theory]
        [InlineData("2147483648", 2147483648L)]
        [InlineData("-2147483649", -2147483649L)]
        [InlineData("1234567890123456789", 1234567890123456789L)]
        public void Read_IntegerBeyondInt32Range_ReturnsLong(string json, long expected)
        {
            object? result = Read(json);

            result.Should().BeOfType<long>().And.Be(expected);
        }

        [Fact]
        public void Read_FractionalNumber_DoubleFormat_ReturnsDouble()
        {
            object? result = Read("12345.67");

            result.Should().BeOfType<double>().And.Be(12345.67);
        }

        [Fact]
        public void Read_FractionalNumber_DecimalFormat_ReturnsExactDecimal()
        {
            // 28 significant digits: a double cannot hold this value exactly.
            ExpandoObjectConverter converter = new(FloatFormat.Decimal, UnknownNumberFormat.Error, ObjectFormat.Expando);

            object? result = Read("1234567890.123456789012345678", converter);

            result.Should().BeOfType<decimal>().And.Be(1234567890.123456789012345678m);
        }

        [Fact]
        public void Read_NumberBeyondDecimalRange_DecimalFormatAndErrorFormat_ThrowsJsonException()
        {
            ExpandoObjectConverter converter = new(FloatFormat.Decimal, UnknownNumberFormat.Error, ObjectFormat.Expando);

            Action act = () => Read("1e30", converter);

            act.Should().Throw<JsonException>();
        }

        [Fact]
        public void Read_NumberBeyondDecimalRange_DecimalFormatAndJsonElementFormat_ReturnsJsonElementWithRawNumber()
        {
            ExpandoObjectConverter converter = new(FloatFormat.Decimal, UnknownNumberFormat.JsonElement, ObjectFormat.Expando);

            object? result = Read("1e30", converter);

            result.Should().BeOfType<JsonElement>().Which.GetRawText().Should().Be("1e30");
        }

        [Fact]
        public void Read_NumberBeyondDoubleRange_DoubleFormat_ReturnsPositiveInfinity()
        {
            object? result = Read("1e400");

            result.Should().BeOfType<double>().And.Be(double.PositiveInfinity);
        }

        // Read: arrays

        [Fact]
        public void Read_ArrayOfIntegers_ReturnsIntArray()
        {
            object? result = Read("[1,2,3]");

            result.Should().BeOfType<int[]>().And.BeEquivalentTo(new[] { 1, 2, 3 });
        }

        [Fact]
        public void Read_ArrayOfStrings_ReturnsStringArray()
        {
            object? result = Read("[\"a\",\"b\"]");

            result.Should().BeOfType<string[]>().And.BeEquivalentTo(new[] { "a", "b" });
        }

        [Fact]
        public void Read_ArrayOfObjects_ReturnsExpandoObjectArray()
        {
            object? result = Read("""[{"a":1},{"a":2}]""");

            result.Should().BeOfType<ExpandoObject[]>();
        }

        [Fact]
        public void Read_EmptyArray_ReturnsEmptyObjectArray()
        {
            object? result = Read("[]");

            result.Should().BeOfType<object[]>().Which.Should().BeEmpty();
        }

        [Theory]
        [InlineData("abc", "2025-01-14")]
        [InlineData("2025-01-14", "abc")]
        [InlineData("abc", "d3b07384-d9a6-4f98-b56b-678ab1f8f7cd")]
        [InlineData("2025-01-14", "D3B07384-D9A6-4F98-B56B-678AB1F8F7CD")]
        [InlineData("2025-01-14T12:34:56Z", "2025-01-14T12:34:56+05:00")]
        public void Read_ArrayOfStringsWithDifferentDetectedTypes_ReturnsTextsAsWritten(string first, string second)
        {
            object? result = Read($"[\"{first}\",\"{second}\"]");

            result.Should().BeOfType<string[]>().Which.Should().Equal(first, second);
        }

        [Fact]
        public void Read_ArrayOfDateStrings_ReturnsDateTimeArray()
        {
            object? result = Read("""["2025-01-14","2025-01-15"]""");

            result.Should().BeOfType<DateTime[]>()
                .Which.Should().Equal(new DateTime(2025, 1, 14), new DateTime(2025, 1, 15));
        }

        [Fact]
        public void Read_ArrayOfGuidStrings_ReturnsGuidArray()
        {
            object? result = Read("""["d3b07384-d9a6-4f98-b56b-678ab1f8f7cd"]""");

            result.Should().BeOfType<Guid[]>()
                .Which.Should().Equal(Guid.Parse("d3b07384-d9a6-4f98-b56b-678ab1f8f7cd"));
        }

        [Theory]
        [InlineData("[[1,2],[]]", 0, 1)]
        [InlineData("[[],[1]]", 1, 0)]
        [InlineData("[[],[1],[]]", 1, 0)]
        public void Read_EmptyNestedArray_TakesTheTypeOfItsSiblings(string json, int filledIndex, int emptyIndex)
        {
            object? result = Read(json);

            int[][] arrays = result.Should().BeOfType<int[][]>().Subject;
            arrays[filledIndex].Should().NotBeEmpty();
            arrays[emptyIndex].Should().BeEmpty();
        }

        [Fact]
        public void Read_AllNestedArraysEmpty_ReturnsEmptyObjectArrays()
        {
            object? result = Read("[[],[]]");

            object[][] arrays = result.Should().BeOfType<object[][]>().Subject;
            arrays.Should().HaveCount(2).And.OnlyContain(x => x.GetType() == typeof(object[]) && x.Length == 0);
        }

        [Theory]
        [InlineData("""[["abc"],["2025-01-14"]]""")]
        [InlineData("""[["abc","2025-01-14"],["2025-01-15"]]""")]
        [InlineData("""[["2025-01-14"],["D3B07384-D9A6-4F98-B56B-678AB1F8F7CD"]]""")]
        [InlineData("""[["2025-01-14"],[],["abc"]]""")]
        public void Read_NestedStringsWithDifferentDetectedTypes_ReturnsTextsAsWritten(string json)
        {
            object? result = Read(json);

            result.Should().BeOfType<string[][]>();
            JsonSerializer.Serialize(result).Should().Be(json);
        }

        [Fact]
        public void Read_DeeplyNestedStringsWithDifferentDetectedTypes_ReturnsTextsAsWritten()
        {
            string json = """[[["abc"]],[["2025-01-14"]]]""";

            object? result = Read(json);

            result.Should().BeOfType<string[][][]>();
            JsonSerializer.Serialize(result).Should().Be(json);
        }

        [Fact]
        public void Read_NestedDateStrings_ReturnsNestedDateTimeArrays()
        {
            object? result = Read("""[["2025-01-14"],["2025-01-15"]]""");

            result.Should().BeOfType<DateTime[][]>();
        }

        [Fact]
        public void Read_NestedGuidStrings_ReturnsNestedGuidArrays()
        {
            object? result = Read("""[["d3b07384-d9a6-4f98-b56b-678ab1f8f7cd"],[]]""");

            result.Should().BeOfType<Guid[][]>();
        }

        [Theory]
        [InlineData("[[[]],[[1]]]")]
        [InlineData("[[[1]],[[]]]")]
        [InlineData("[[[1]],[]]")]
        public void Read_EmptyArrayAtAnyDepth_TakesTheTypeOfTheOtherArrays(string json)
        {
            object? result = Read(json);

            result.Should().BeOfType<int[][][]>();
            JsonSerializer.Serialize(result).Should().Be(json);
        }

        [Fact]
        public void Read_AllDeeplyNestedArraysEmpty_ReturnsEmptyObjectArrays()
        {
            object? result = Read("[[[]],[[]]]");

            result.Should().BeOfType<object[][][]>();
        }

        [Fact]
        public void Read_ArraysInDifferentObjects_AreTypedIndependently()
        {
            object? result = Read("""[{"a":[]},{"a":[1]}]""");

            ExpandoObject[] items = result.Should().BeOfType<ExpandoObject[]>().Subject;
            ((IDictionary<string, object?>)items[0])["a"].Should().BeOfType<object[]>();
            ((IDictionary<string, object?>)items[1])["a"].Should().BeOfType<int[]>();
        }

        [Theory]
        [InlineData("[1,\"a\"]")]
        [InlineData("[1,3000000000]")]
        [InlineData("[\"a\",1]")]
        [InlineData("[1,2.5]")]
        [InlineData("[[1],[\"a\"]]")]
        [InlineData("[\"2025-01-14\",1]")]
        [InlineData("[\"abc\",\"2025-01-14\",true]")]
        [InlineData("[[],1]")]
        [InlineData("[\"a\",[]]")]
        [InlineData("[[],[1],[\"a\"]]")]
        [InlineData("[[\"a\"],\"b\"]")]
        [InlineData("[[[]],[1]]")]
        [InlineData("[[[1]],[[\"a\"]]]")]
        [InlineData("[[1],[null]]")]
        public void Read_ArrayWithMixedTypes_ThrowsJsonException(string json)
        {
            Action act = () => Read(json);

            act.Should().Throw<JsonException>().WithMessage("JSON arrays with mixed element types are not supported.*");
        }

        [Theory]
        [InlineData("[null,1]")]
        [InlineData("[1,null]")]
        [InlineData("[null]")]
        [InlineData("[null,null]")]
        public void Read_ArrayWithNullElement_ThrowsJsonException(string json)
        {
            Action act = () => Read(json);

            act.Should().Throw<JsonException>().WithMessage("JSON arrays with mixed element types are not supported.*");
        }

        // Read: objects

        [Fact]
        public void Read_Object_ExpandoFormat_ReturnsExpandoObject()
        {
            object? result = Read("""{"name":"lol","count":2}""");

            result.Should().BeOfType<ExpandoObject>();
            ((IDictionary<string, object>)result!).Should().BeEquivalentTo(new Dictionary<string, object> { ["name"] = "lol", ["count"] = 2 });
        }

        [Fact]
        public void Read_Object_DictionaryFormat_ReturnsDictionary()
        {
            ExpandoObjectConverter converter = new(FloatFormat.Double, UnknownNumberFormat.Error, ObjectFormat.Dictionary);

            object? result = Read("""{"name":"lol","count":2}""", converter);

            result.Should().BeOfType<Dictionary<string, object>>()
                .Which.Should().BeEquivalentTo(new Dictionary<string, object> { ["name"] = "lol", ["count"] = 2 });
        }

        [Theory]
        [InlineData(ObjectFormat.Expando)]
        [InlineData(ObjectFormat.Dictionary)]
        public void Read_EmptyObject_ReturnsEmptyDictionary(ObjectFormat objectFormat)
        {
            ExpandoObjectConverter converter = new(FloatFormat.Double, UnknownNumberFormat.Error, objectFormat);

            object? result = Read("{}", converter);

            result.Should().BeAssignableTo<IDictionary<string, object>>().Which.Should().BeEmpty();
        }

        [Fact]
        public void Read_NestedObjectsAndArrays_ExpandoFormat_KeepsFormatAtEveryLevel()
        {
            object? result = Read("""{"child":{"items":[{"id":1}]}}""");

            IDictionary<string, object?> root = (IDictionary<string, object?>)result.Should().BeOfType<ExpandoObject>().Subject;
            IDictionary<string, object?> child = (IDictionary<string, object?>)root["child"].Should().BeOfType<ExpandoObject>().Subject;
            ExpandoObject[] items = child["items"].Should().BeOfType<ExpandoObject[]>().Subject;
            ((IDictionary<string, object?>)items[0])["id"].Should().Be(1);
        }

        [Fact]
        public void Read_NestedObjectsAndArrays_DictionaryFormat_KeepsFormatAtEveryLevel()
        {
            ExpandoObjectConverter converter = new(FloatFormat.Double, UnknownNumberFormat.Error, ObjectFormat.Dictionary);

            object? result = Read("""{"child":{"items":[{"id":1}]}}""", converter);

            Dictionary<string, object> root = result.Should().BeOfType<Dictionary<string, object>>().Subject;
            Dictionary<string, object> child = root["child"].Should().BeOfType<Dictionary<string, object>>().Subject;
            Dictionary<string, object>[] items = child["items"].Should().BeOfType<Dictionary<string, object>[]>().Subject;
            items[0]["id"].Should().Be(1);
        }

        [Theory]
        [InlineData(ObjectFormat.Expando)]
        [InlineData(ObjectFormat.Dictionary)]
        public void Read_ObjectWithDuplicateKey_DefaultOptions_LastValueWins(ObjectFormat objectFormat)
        {
            ExpandoObjectConverter converter = new(FloatFormat.Double, UnknownNumberFormat.Error, objectFormat);

            object? result = Read("""{"a":1,"a":2}""", converter);

            result.Should().BeAssignableTo<IDictionary<string, object>>()
                .Which.Should().BeEquivalentTo(new Dictionary<string, object> { ["a"] = 2 });
        }

        [Theory]
        [InlineData(ObjectFormat.Expando)]
        [InlineData(ObjectFormat.Dictionary)]
        public void Read_ObjectWithDuplicateKey_AllowDuplicatePropertiesFalse_ThrowsJsonException(ObjectFormat objectFormat)
        {
            JsonSerializerOptions options = CreateOptions(new ExpandoObjectConverter(FloatFormat.Double, UnknownNumberFormat.Error, objectFormat));
            options.AllowDuplicateProperties = false;

            Action act = () => JsonSerializer.Deserialize<object>("""{"a":1,"a":2}""", options);

            act.Should().Throw<JsonException>();
        }

        // Read: failure paths

        [Fact]
        public void Read_TruncatedJson_ThrowsJsonException()
        {
            Action act = () => Read("""{"a":[1,2""");

            act.Should().Throw<JsonException>();
        }
    }
}
