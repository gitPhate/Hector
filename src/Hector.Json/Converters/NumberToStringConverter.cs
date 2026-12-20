using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hector.Json.Converters
{
    public sealed class NumberToStringConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType switch
            {
                JsonTokenType.Number => reader.GetRawNumberText(),
                JsonTokenType.String => reader.GetString(),
                _ => throw new NotSupportedException($"Cannot handle the current value")
            };

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }
}
