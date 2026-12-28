using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace Hector.Excel
{
    /// <param name="RowStyle">
    /// Style for a given row number. Keep the set of distinct styles it returns small and bounded (e.g. two styles
    /// alternated for banding): a workbook keeps at most 4,000 distinct cell styles, and any further new style is
    /// silently ignored (the cell keeps its number format and link look only).
    /// </param>
    /// <param name="NumberFormatMap">
    /// Excel number format codes (e.g. <c>#,##0.00</c>), not .NET format strings, by value type. They override the default
    /// formats. They have no visible effect on types written as text (e.g. <c>TimeSpan</c>, <c>DateTimeOffset</c>,
    /// <c>Guid</c>, enums).
    /// </param>
    /// <param name="CellStyle">
    /// Style for a single cell, as (row number, 0-based column index, the row's values); numbering as in
    /// <paramref name="RowStyle"/>. Also called for the header row, where the values are the column names.
    /// It is merged on top of <paramref name="HeaderStyle"/> and <paramref name="RowStyle"/>: its colors and alignment
    /// win, while Bold/Italic/Underline/WrapText are OR-ed. Return <c>null</c> to add nothing.
    /// It must be a pure function of its arguments (with <see cref="AutoFitMode.Sample"/> and <see cref="AutoFitMode.Exact"/>
    /// the rows are read twice, so it may be called twice per cell) and must not keep the values array, which
    /// is reused between rows. The 4,000 distinct styles cap described for <paramref name="RowStyle"/> applies.
    /// </param>
    /// <param name="WriteHighPrecisionNumbersAsText">
    /// What to do with a <c>decimal</c>, <c>long</c> or <c>ulong</c> with more than 15 significant digits, which a numeric
    /// cell cannot hold exactly. When <c>false</c> the write throws; when <c>true</c> the value is written as text, with all
    /// its digits and without a number format: Excel does not treat that cell as a number (e.g. <c>SUM</c> skips it).
    /// </param>
    public sealed record ExcelWriterOptions(
        string Author,
        string Title,
        bool FormatIntegerValues = false,
        bool CreateHeaderRow = true,
        bool AutoFilterHeader = true,
        ExcelStyle? HeaderStyle = null,
        Func<int, ExcelStyle?>? RowStyle = null,
        Dictionary<Type, string>? NumberFormatMap = null,
        ColumnWidthOptions? ColumnWidths = null,
        bool DetectHyperlinks = true,
        string? Subject = null,
        Func<int, int, object?[], ExcelStyle?>? CellStyle = null,
        bool WriteHighPrecisionNumbersAsText = false);

    public sealed record ExcelStyle(
        Color? BackgroundColor = null,
        Color? FontColor = null,
        bool Bold = false,
        bool Italic = false,
        bool Underline = false,
        bool WrapText = false,
        ExcelHorizontalAlignment? HorizontalAlignment = null);

    public enum ExcelHorizontalAlignment
    {
        Left,
        Center,
        Right
    }

    public static class ExcelColor
    {
        public static Color FromHex(string hex)
        {
            if (hex is null)
            {
                throw new ArgumentNullException(nameof(hex));
            }

            string digits = hex.StartsWith("#", StringComparison.Ordinal) ? hex.Substring(1) : hex;
            if (digits.Length != 6)
            {
                throw new FormatException($"'{hex}' is not a valid hex color. Expected 6 hex digits, optionally prefixed with '#'.");
            }

            byte r = byte.Parse(digits.Substring(0, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            byte g = byte.Parse(digits.Substring(2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            byte b = byte.Parse(digits.Substring(4, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

            return Color.FromArgb(r, g, b);
        }
    }

    public enum AutoFitMode
    {
        /// <summary>No measuring: Excel's default column width.</summary>
        None,
        /// <summary>Widths come from the header and the first <see cref="ColumnWidthOptions.SampleRows"/> rows. Later rows can be wider than the column.</summary>
        Sample,
        /// <summary>Widths come from every row. A streamed source is written to a temp file first, so memory stays flat.</summary>
        Exact,
        /// <summary>Widths come only from <see cref="ColumnWidthOptions.ColumnWidths"/>, by column name.</summary>
        Explicit
    }

    public sealed record ColumnWidthOptions(
        AutoFitMode Mode = AutoFitMode.None,
        double MinWidth = 8,
        double MaxWidth = 60,
        double Padding = 0.75,
        int SampleRows = 1_000,
        IReadOnlyDictionary<string, double>? ColumnWidths = null);

    [AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
    public class ExcelFieldAttribute : Attribute
    {
        private ushort? _order;

        public string ColumnName { get; set; }

        // Attribute named arguments cannot be nullable, so "no order" is exposed through HasOrder rather than a ushort? property.
        public ushort Order
        {
            get => _order ?? 0;
            set => _order = value;
        }

        public bool HasOrder => _order.HasValue;

        public ExcelFieldAttribute(ushort order)
            : this(string.Empty, order)
        {
        }

        /// <param name="columnName">The column header. When blank, the property name is used.</param>
        public ExcelFieldAttribute(string columnName)
        {
            ColumnName = columnName;
        }

        public ExcelFieldAttribute(string columnName, ushort order)
        {
            ColumnName = columnName;
            Order = order;
        }
    }

    public enum HeaderMode { HasHeader, NoHeader, SkipHeader }
}
