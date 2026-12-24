using System;
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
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

        private object ReadArray(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            ArrayList list = [];
            List<string> texts = [];
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray)
                {
                    return ToTypedArray(list, texts);
                }
                if (reader.TokenType == JsonTokenType.String)
                {
                    texts.Add(reader.GetString()!);
                }
                list.Add(Read(ref reader, typeof(object), options));
            }
            throw new JsonException();
        }

        private static object ToTypedArray(ArrayList list, List<string> texts)
        {
            if (list.Count == 0)
            {
                return Array.Empty<object>();
            }

            Type? elementType = FindElementType(list);
            if (elementType?.IsArray == true)
            {
                RetypeEmptyArrays(list, elementType);
            }

            foreach (object? item in list)
            {
                if (item?.GetType() != elementType || elementType is null)
                {
                    // Strings detected as different types are still all strings in the JSON
                    return texts.Count == list.Count
                        ? texts.ToArray()
                        : throw new JsonException("JSON arrays with mixed element types are not supported.");
                }
            }

            return list.ToArray(elementType!);
        }

        // An empty array has no type of its own, so the first element that is not one decides
        private static Type? FindElementType(ArrayList list)
        {
            foreach (object? item in list)
            {
                if (item is not Array { Length: 0 })
                {
                    return item?.GetType();
                }
            }

            return list[0]!.GetType();
        }

        private static void RetypeEmptyArrays(ArrayList list, Type arrayType)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is Array { Length: 0 })
                {
                    list[i] = Array.CreateInstanceFromArrayType(arrayType, 0);
                }
            }
        }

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
