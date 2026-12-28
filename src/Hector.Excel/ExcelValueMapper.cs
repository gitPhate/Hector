using SpreadCheetah;
using SpreadCheetah.Styling;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hector.Excel
{
    internal static class ExcelValueMapper
    {
        public static string? GetNumberFormat(Type declaredType, IReadOnlyDictionary<Type, string> numberFormatMap)
        {
            if (numberFormatMap.TryGetValue(declaredType, out string? format))
            {
                return format;
            }

            Type? underlyingType = Nullable.GetUnderlyingType(declaredType);
            return underlyingType is not null && numberFormatMap.TryGetValue(underlyingType, out string? underlyingFormat)
                ? underlyingFormat
                : null;
        }

        // SpreadCheetah rejects a hyperlink whose friendly name (the cell text) or percent-encoded URI is longer than this.
        private const int MaxHyperlinkLength = 255;

        // Excel's hard limit on the text of a single cell; a longer cell makes the file unreadable.
        public const int MaxCellTextLength = 32767;

        public static void EnsureCellTextFits(string? text, string columnName, int rowNumber)
        {
            if (text is not null && text.Length > MaxCellTextLength)
            {
                throw new InvalidOperationException(
                    $"Cell text in column '{columnName}', row {rowNumber} is {text.Length} characters long; Excel allows at most {MaxCellTextLength}.");
            }
        }

        // Excel's precision: a numeric cell keeps this many significant digits.
        public const int MaxSignificantDigits = 15;

        private const long FirstIntegerBeyondPrecision = 1_000_000_000_000_000;

        public static bool ExceedsNumericPrecision(object? value) =>
            value switch
            {
                decimal m => ExceedsNumericPrecision(m),
                long l => ExceedsNumericPrecision((decimal)l),
                ulong ul => ExceedsNumericPrecision((decimal)ul),
                _ => false
            };

        private static bool ExceedsNumericPrecision(decimal value)
        {
            // The digits without sign and decimal point: the significant ones are what is left without the trailing zeros
            int[] bits = decimal.GetBits(value);
            decimal digits = new(bits[0], bits[1], bits[2], isNegative: false, scale: 0);

            while (digits >= FirstIntegerBeyondPrecision && digits % 10 == 0)
            {
                digits /= 10;
            }

            return digits >= FirstIntegerBeyondPrecision;
        }

        public static bool TryGetHyperlink(object? value, out Uri? uri)
        {
            if (value is string text
                && text.Length <= MaxHyperlinkLength
                && (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                && Uri.TryCreate(text, UriKind.Absolute, out Uri? parsed)
                && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
                // SpreadCheetah throws on these while the rows are being written, aborting the whole workbook.
                && parsed.IsWellFormedOriginalString()
                && parsed.AbsoluteUri.Length <= MaxHyperlinkLength)
            {
                uri = parsed;
                return true;
            }

            uri = null;
            return false;
        }

        public static Cell ToHyperlinkCell(string text, Uri uri, StyleId? styleId) =>
            new(Formula.Hyperlink(uri, text), text, styleId);

        private const int FirstExcelYear = 1900;

        // Excel has no date before 1900: as serials those would show as "########", and years 1 to 99 throw while writing.
        // A default value becomes an empty cell and any other date ISO text, both of which the reader converts back.
        private static Cell ToDateCell(DateTime date, StyleId? styleId)
        {
            if (date.Year >= FirstExcelYear)
            {
                return new Cell(date, styleId);
            }

            if (date == default)
            {
                return new Cell((string?)null, styleId);
            }

            string format = date.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss.FFFFFFF";

            return new Cell(date.ToString(format, CultureInfo.InvariantCulture), styleId);
        }

        public static Cell ToCell(object? value, StyleId? styleId)
        {
            switch (value)
            {
                case null:
                case DBNull:
                    return new Cell((string?)null, styleId);
                case string s:
                    return new Cell(s, styleId);
                case int i:
                    return new Cell(i, styleId);
                case long l:
                    return new Cell(l, styleId);
                // NaN and the infinities have no representation in the format: written as numbers, Excel cannot open the file.
                case float f when !float.IsFinite(f):
                case double nonFinite when !double.IsFinite(nonFinite):
                    return new Cell((string?)null, styleId);
                case float f:
                    return new Cell(f, styleId);
                case double d:
                    return new Cell(d, styleId);
                case decimal m:
                    return new Cell(m, styleId);
                case bool b:
                    return new Cell(b, styleId);
                case DateTime dt:
                    return ToDateCell(dt, styleId);
                case DateOnly date:
                    return ToDateCell(date.ToDateTime(TimeOnly.MinValue), styleId);
                case TimeOnly time:
                    // Excel stores a time of day as the fraction of a day
                    return new Cell(time.ToTimeSpan().TotalDays, styleId);
                case short sh:
                    return new Cell((int)sh, styleId);
                case ushort us:
                    return new Cell((int)us, styleId);
                case byte by:
                    return new Cell((int)by, styleId);
                case sbyte sb:
                    return new Cell((int)sb, styleId);
                case uint ui:
                    return new Cell((long)ui, styleId);
                case ulong ul:
                    return new Cell((decimal)ul, styleId);
                case char c:
                    return new Cell(c.ToString(), styleId);
                default:
                    return new Cell(GetTextForm(value) ?? Convert.ToString(value, CultureInfo.InvariantCulture), styleId);
            }
        }

        // The text written for the types that Excel has no cell type for, whatever their number format; null for any other
        // value.
        public static string? GetTextForm(object? value) =>
            value switch
            {
                Enum e => e.ToString(),
                Guid g => g.ToString(),
                TimeSpan ts => ts.ToString(null, CultureInfo.InvariantCulture),
                // The default invariant format plus the fractions of a second, which it drops
                DateTimeOffset dto => dto.ToString("MM/dd/yyyy HH:mm:ss.FFFFFFF zzz", CultureInfo.InvariantCulture),
                _ => null
            };
    }
}
