using SpreadCheetah;
using SpreadCheetah.Styling;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Hector.Excel
{
    internal sealed class ExcelStyleRegistry(Spreadsheet spreadsheet)
    {
        private const int MaxDistinctStyles = 256;

        private static readonly Color HyperlinkColor = Color.Blue;
        private readonly Dictionary<(ExcelStyle? Style, string? NumberFormat, bool IsHyperlink), StyleId?> _cache = [];

        // Last resolved style per column. Valid only for the row style it was resolved under; BeginRow drops
        // the slots when that changes, so the common case (same row style for every row) skips the dictionary.
        private ColumnSlot[] _slots = [];
        private ExcelStyle? _slotRowStyle;

        private struct ColumnSlot
        {
            public bool IsSet;
            public string? NumberFormat;
            public bool IsHyperlink;
            public StyleId? StyleId;
        }

        public void BeginRow(ExcelStyle? rowStyle)
        {
            if (Equals(_slotRowStyle, rowStyle))
            {
                return;
            }

            _slotRowStyle = rowStyle;
            Array.Clear(_slots, 0, _slots.Length);
        }

        /// <summary>Same as <see cref="GetOrAdd(ExcelStyle?, string?, bool)"/> for the row style passed to <see cref="BeginRow"/>, remembering the last result per column.</summary>
        public StyleId? GetOrAdd(int column, string? numberFormat, bool isHyperlink)
        {
            if (column >= _slots.Length)
            {
                Array.Resize(ref _slots, column + 1);
            }

            ref ColumnSlot slot = ref _slots[column];

            if (slot.IsSet && slot.IsHyperlink == isHyperlink && string.Equals(slot.NumberFormat, numberFormat, StringComparison.Ordinal))
            {
                return slot.StyleId;
            }

            StyleId? styleId = GetOrAdd(_slotRowStyle, numberFormat, isHyperlink);
            slot = new ColumnSlot { IsSet = true, NumberFormat = numberFormat, IsHyperlink = isHyperlink, StyleId = styleId };
            return styleId;
        }

        public StyleId? GetOrAdd(ExcelStyle? style, string? numberFormat = null, bool isHyperlink = false)
        {
            (ExcelStyle? Style, string? NumberFormat, bool IsHyperlink) key = (style, numberFormat, isHyperlink);

            if (_cache.TryGetValue(key, out StyleId? cached))
            {
                return cached;
            }

            if (_cache.Count >= MaxDistinctStyles)
            {
                // Past the cap the cell is written unstyled: throwing here would happen mid-write, after rows
                // were already flushed, leaving the caller with a truncated file. Almost always caused by
                // ExcelWriterOptions.RowStyle returning a unique style per row.
                return null;
            }

            Style? mergedStyle = BuildStyle(style, numberFormat, isHyperlink);
            StyleId? styleId = mergedStyle is null ? null : spreadsheet.AddStyle(mergedStyle);

            _cache[key] = styleId;
            return styleId;
        }

        private static Style? BuildStyle(ExcelStyle? style, string? numberFormat, bool isHyperlink)
        {
            if (style is null && numberFormat is null && !isHyperlink)
            {
                return null;
            }

            Style result = new();

            if (style?.BackgroundColor is Color backgroundColor)
            {
                result.Fill.Color = backgroundColor;
            }

            result.Font.Bold = style?.Bold ?? false;
            result.Font.Italic = style?.Italic ?? false;

            if (isHyperlink)
            {
                result.Font.Color = HyperlinkColor;
                result.Font.Underline = Underline.Single;
            }
            else
            {
                if (style?.FontColor is Color fontColor)
                {
                    result.Font.Color = fontColor;
                }

                if (style?.Underline == true)
                {
                    result.Font.Underline = Underline.Single;
                }
            }

            result.Alignment.WrapText = style?.WrapText ?? false;

            if (style?.HorizontalAlignment is ExcelHorizontalAlignment horizontalAlignment)
            {
                result.Alignment.Horizontal = horizontalAlignment switch
                {
                    ExcelHorizontalAlignment.Left => HorizontalAlignment.Left,
                    ExcelHorizontalAlignment.Center => HorizontalAlignment.Center,
                    ExcelHorizontalAlignment.Right => HorizontalAlignment.Right,
                    _ => throw new ArgumentOutOfRangeException(nameof(style), horizontalAlignment, null)
                };
            }

            if (numberFormat is not null)
            {
                result.Format = NumberFormat.Custom(numberFormat);
            }

            return result;
        }
    }
}
