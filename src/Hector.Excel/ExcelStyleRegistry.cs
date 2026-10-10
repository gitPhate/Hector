using SpreadCheetah;
using SpreadCheetah.Styling;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Hector.Excel
{
    internal sealed class ExcelStyleRegistry
    {
        private const int MaxDistinctStyles = 256;

        private static readonly Color HyperlinkColor = Color.Blue;

        private readonly Spreadsheet _spreadsheet;
        private readonly Dictionary<(ExcelStyle? Style, string? NumberFormat, bool IsHyperlink), StyleId?> _cache = [];

        public ExcelStyleRegistry(Spreadsheet spreadsheet)
        {
            _spreadsheet = spreadsheet;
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
                throw new InvalidOperationException(
                    $"More than {MaxDistinctStyles} distinct cell styles were requested while writing this sheet. " +
                    "This is almost always caused by ExcelWriterOptions.RowStyle returning a unique ExcelStyle per row " +
                    "instead of a small, bounded set of styles (e.g. two styles alternated for row banding).");
            }

            Style? mergedStyle = BuildStyle(style, numberFormat, isHyperlink);
            StyleId? styleId = mergedStyle is null ? null : _spreadsheet.AddStyle(mergedStyle);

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
