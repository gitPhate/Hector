using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hector.Json.Converters
{
    // credits: https://stackoverflow.com/a/65974452/4499267
    public class ExpandoObjectConverter(FloatFormat floatFormat, UnknownNumberFormat unknownNumberFormat, ObjectFormat objectFormat)
        : JsonConverter<object>
    {
        public FloatFormat FloatFormat { get; } = floatFormat;
        public UnknownNumberFormat UnknownNumberFormat { get; } = unknownNumberFormat;
        public ObjectFormat ObjectFormat { get; } = objectFormat;

        public ExpandoObjectConverter() : this(FloatFormat.Double, UnknownNumberFormat.Error, ObjectFormat.Expando) { }

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            if (value.GetType() == typeof(object))
            {
                writer.WriteStartObject();
                writer.WriteEndObject();
            }
            else
            {
                JsonSerializer.Serialize(writer, value, value.GetType(), options);
            }
        }

        public override object Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType switch
            {
                JsonTokenType.Null => null!,
                JsonTokenType.False => false,
                JsonTokenType.True => true,
                JsonTokenType.String => reader switch
                {
                    // TryGetDateTime returns Local only for a numeric offset, after converting to the machine's time zone
                    _ when reader.TryGetDateTime(out DateTime dateValue) && dateValue.Kind != DateTimeKind.Local => dateValue,
                    _ when reader.TryGetDateTimeOffset(out DateTimeOffset dateOffsetValue) => dateOffsetValue,
                    _ when reader.TryGetGuid(out Guid guid) => guid,
                    _ => reader.GetString() ?? string.Empty
                },
                JsonTokenType.Number => reader switch
                {
                    _ when reader.TryGetInt32(out int i) => i,
                    _ when reader.TryGetInt64(out long l) => l,
                    _ when FloatFormat == FloatFormat.Decimal && reader.TryGetDecimal(out decimal m) => m,
                    _ when FloatFormat == FloatFormat.Double && reader.TryGetDouble(out double d) => d,
                    _ when UnknownNumberFormat == UnknownNumberFormat.JsonElement =>
                        JsonDocument.ParseValue(ref reader).RootElement.Clone(),
                    _ => throw new JsonException("Cannot parse current value as a number")
                },
                JsonTokenType.StartArray => ReadArray(ref reader, options),
                JsonTokenType.StartObject => ReadObject(ref reader, options),
                _ => throw new JsonException($"Unknown token {reader.TokenType}")
            };

        // Nested arrays are built only after the outermost one is read, as their type depends on the others at the same depth
        private Array ReadArray(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            List<object?> elements = ReadElements(ref reader, options);

            return BuildArray(elements, FindElementType([elements]));
        }

        private List<object?> ReadElements(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            List<object?> elements = [];
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.EndArray:
                        return elements;

                    case JsonTokenType.StartArray:
                        elements.Add(ReadElements(ref reader, options));
                        break;

                    case JsonTokenType.String:
                        elements.Add(new StringElement(Read(ref reader, typeof(object), options), reader.GetString()!));
                        break;

                    default:
                        elements.Add(Read(ref reader, typeof(object), options));
                        break;
                }
            }
            throw new JsonException();
        }

        // Takes all the arrays found at one depth and returns the element type they share
        private static Type FindElementType(List<object?>[] arrays)
        {
            var elements = arrays.SelectMany(x => x).ToArray();

            // Empty arrays have no type of their own
            if (elements.Length == 0)
            {
                return typeof(object);
            }

            if (elements.All(x => x is List<object?>))
            {
                return FindElementType(elements.Cast<List<object?>>().ToArray()).MakeArrayType();
            }

            Type? elementType = GetDetectedType(elements[0]);
            if (elementType is not null && elements.All(x => GetDetectedType(x) == elementType))
            {
                return elementType;
            }

            // Strings detected as different types are still all strings in the JSON
            return elements.All(x => x is StringElement)
                ? typeof(string)
                : throw new JsonException("JSON arrays with mixed element types are not supported.");
        }

        private static Type? GetDetectedType(object? element) =>
            element is StringElement text ? text.Value.GetType() : element?.GetType();

        private static Array BuildArray(List<object?> elements, Type elementType)
        {
            Array array = Array.CreateInstance(elementType, elements.Count);
            for (int i = 0; i < elements.Count; i++)
            {
                object? value = elements[i] switch
                {
                    List<object?> nested => BuildArray(nested, elementType.GetElementType()!),
                    StringElement text => elementType == typeof(string) ? text.Text : text.Value,
                    _ => elements[i]
                };
                array.SetValue(value, i);
            }

            return array;
        }

        private sealed record StringElement(object Value, string Text);

        private IDictionary<string, object> ReadObject(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            IDictionary<string, object> dict = CreateDictionary();
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.EndObject:
                        return dict;

                    case JsonTokenType.PropertyName:
                        {
                            string key = reader.GetString()!;
                            reader.Read();
                            if (!options.AllowDuplicateProperties && dict.ContainsKey(key))
                            {
                                throw new JsonException($"Duplicate property '{key}'.");
                            }

                            dict[key] = Read(ref reader, typeof(object), options);
                        }
                        break;

                    default:
                        break;
                }
            }
            throw new JsonException();
        }

        private IDictionary<string, object> CreateDictionary() =>
            ObjectFormat == ObjectFormat.Expando ? new ExpandoObject() : new Dictionary<string, object>();
    }

    public enum FloatFormat
    {
        Double,
        Decimal,
    }

    public enum UnknownNumberFormat
    {
        Error,
        JsonElement,
    }

    public enum ObjectFormat
    {
        Expando,
        Dictionary,
    }
}
