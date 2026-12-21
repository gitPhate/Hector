using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Hector.Json.Converters
{
    internal static class Utf8JsonReaderExtensions
    {
        /// <summary>
        /// Returns the text of the current number token as written in the JSON.
        /// <see cref="Utf8JsonReader.GetString"/> throws for number tokens.
        /// </summary>
        internal static string GetRawNumberText(this Utf8JsonReader reader) =>
            reader.HasValueSequence
                ? Encoding.UTF8.GetString(reader.ValueSequence.ToArray())
                : Encoding.UTF8.GetString(reader.ValueSpan);
    }
}
