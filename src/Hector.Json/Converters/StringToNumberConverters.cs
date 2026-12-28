using System;
using System.Globalization;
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
            string text = reader.TokenType switch
            {
                JsonTokenType.Number => reader.GetRawNumberText(),
                JsonTokenType.String => reader.GetString() ?? string.Empty,
                _ => throw new JsonException($"Cannot read a {reader.TokenType} token as {typeof(T).Name}.")
            };

            try
            {
                return text.ConvertTo<T>(CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                throw new JsonException($"Cannot convert the JSON value to {typeof(T).Name}.", ex);
            }
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteRawValue(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }
    }
}
