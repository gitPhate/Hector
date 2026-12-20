using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hector.Json.Converters
{
    public sealed class StringToInt16Converter : StringToNumberConverter<short>
    {
    }

    public sealed class StringToInt32Converter : StringToNumberConverter<int>
    {
    }

    public sealed class StringToInt64Converter : StringToNumberConverter<long>
    {
    }

    public abstract class StringToNumberConverter<T> : JsonConverter<T> where T : struct
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            object text = reader.TokenType switch
            {
                JsonTokenType.Number => GetRawNumberValue(reader),
                JsonTokenType.String => reader.GetString() ?? string.Empty,
                _ => throw new JsonException($"Cannot read a {reader.TokenType} token as {typeof(T).Name}.")
            };

            try
            {
                return text.ConvertTo<T>();
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                throw new JsonException($"Cannot convert the JSON value to {typeof(T).Name}.", ex);
            }
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteRawValue(value.ToString() ?? string.Empty);
        }

        private static object GetRawNumberValue(Utf8JsonReader reader)
        {
            object value;

            if (reader.TryGetInt32(out int int32value))
            {
                value = int32value.ToString();
            }
            else if (reader.TryGetInt64(out long int64value))
            {
                value = int64value.ToString();
            }
            else if (reader.TryGetInt16(out short int16value))
            {
                value = int16value.ToString();
            }
            else
            {
                value = reader.GetString() ?? throw new NotSupportedException($"Cannot handle the current value");
            }

            return value;
        }
    }
}
