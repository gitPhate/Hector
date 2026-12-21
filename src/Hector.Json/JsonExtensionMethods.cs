using System;
using System.Text.Json;

namespace Hector.Json
{
    public static class JsonExtensionMethods
    {
        private static readonly JsonSerializerOptions _optionsIndented = new(JsonSerializerDefaults.Web) { WriteIndented = true, PropertyNamingPolicy = null };
        private static readonly JsonSerializerOptions _optionsNotIndented = new(JsonSerializerDefaults.Web) { WriteIndented = false, PropertyNamingPolicy = null };

        /// <summary>
        /// Serializes the item to JSON, keeping the property names as declared (no camelCase).
        /// </summary>
        /// <returns>
        /// The JSON text, or an empty string (not <c>"null"</c>) when <paramref name="item"/> is <see langword="null"/>:
        /// <see cref="FromJson{T}(string?)"/> maps an empty string back to <see langword="default"/>.
        /// </returns>
        public static string ToJson(this object? item, bool indent = false)
        {
            if (item is null)
            {
                return string.Empty;
            }

            JsonSerializerOptions options = indent ? _optionsIndented : _optionsNotIndented;
            return JsonSerializer.Serialize(item, options);
        }

        public static T? FromJson<T>(this string? json)
        {
            if (json.IsNullOrBlankString())
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(json!, _optionsNotIndented);
        }

        /// <summary>
        /// Returns the value of a scalar JSON element: <see cref="double"/> for numbers, <see cref="string"/> for strings,
        /// <see cref="bool"/> for booleans, <see langword="null"/> for <c>null</c> and undefined elements.
        /// </summary>
        /// <remarks>
        /// Numbers are always <see cref="double"/>, so integers above 2^53 lose precision
        /// (<c>9007199254740993</c> is returned as <c>9007199254740992</c>).
        /// </remarks>
        /// <exception cref="InvalidCastException">The element is an object or an array.</exception>
        public static object? GetRawValue(this JsonElement jsonElement) =>
            jsonElement.ValueKind switch
            {
                JsonValueKind.Number => jsonElement.GetDouble(),
                JsonValueKind.String => jsonElement.GetString(),
                JsonValueKind.True or JsonValueKind.False => jsonElement.GetBoolean(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => throw new InvalidCastException($"The {nameof(JsonValueKind)} returned is not handled")
            };
    }
}
