using SpreadCheetah.Worksheets;
using System;
using System.Globalization;

namespace Hector.Excel
{
    internal sealed class ColumnWidthAccumulator
    {
        // MS-OI29500 §18.3.1.13: width = Truncate((pixels + padding) / MDW * 256) / 256.
        // MDW (max digit width) is 7px and padding is 5px for Calibri 11 at 96 dpi.
        private const double MaxDigitWidthPx = 7.0;
        private const double CellPaddingPx = 5.0;

        // Excel draws the auto-filter drop-down button inside the header cell, overlapping the header text
        // when the column is only as wide as that text. The button is ~16px at 96 dpi; reserve it (plus a
        // small gap) on top of the measured header text so the caption stays fully readable.
        private const float AutoFilterButtonPx = 18f;

        private readonly float[] _maxPx;
        private readonly ColumnWidthOptions _options;
        private readonly bool _reserveAutoFilterButton;

        public ColumnWidthAccumulator(int columnCount, ColumnWidthOptions options, bool reserveAutoFilterButton = false)
        {
            _maxPx = new float[columnCount];
            _options = options;
            _reserveAutoFilterButton = reserveAutoFilterButton;
        }

        public void Observe(int column, object? value, string? numberFormat, bool bold)
        {
            string text = FormatValue(value, numberFormat);
            float px = FontMetrics.MeasurePx(text, bold, fontSize: 11f);

            if (px > _maxPx[column])
            {
                _maxPx[column] = px;
            }
        }

        public void ObserveHeader(int column, string columnName, bool bold)
        {
            float px = FontMetrics.MeasurePx(columnName, bold, fontSize: 11f);

            if (_reserveAutoFilterButton)
            {
                px += AutoFilterButtonPx;
            }

            if (px > _maxPx[column])
            {
                _maxPx[column] = px;
            }
        }

        public WorksheetOptions Build(string[] columnNames)
        {
            WorksheetOptions worksheetOptions = new();
            double[] widths = ResolveWidths(columnNames);

            for (int i = 0; i < widths.Length; ++i)
            {
                worksheetOptions.Column(i + 1).Width = widths[i];
            }

            return worksheetOptions;
        }

        // SpreadCheetah's own WorksheetOptions column dictionary is internal to that package, so there is
        // no way to read widths back out of a built WorksheetOptions. AutoFitMode.Exact needs the raw
        // resolved widths directly, to hand-write its own <cols> XML fragment when patching the temp file.
        public double[] ResolveWidths(string[] columnNames)
        {
            double[] widths = new double[_maxPx.Length];

            for (int i = 0; i < widths.Length; ++i)
            {
                widths[i] = ResolveWidth(i, columnNames[i]);
            }

            return widths;
        }

        private double ResolveWidth(int column, string columnName)
        {
            if (_options.ColumnWidths is not null && _options.ColumnWidths.TryGetValue(columnName, out double explicitWidth))
            {
                return explicitWidth;
            }

            double measured = (Math.Truncate((_maxPx[column] + CellPaddingPx) / MaxDigitWidthPx * 256) / 256) + _options.Padding;
            return Math.Max(_options.MinWidth, Math.Min(_options.MaxWidth, measured));
        }

        // Without an explicit number format Excel shows General: about 11 significant characters for floating point
        // and TRUE/FALSE for booleans, not the full-precision invariant strings ToString() would give
        private static string FormatValue(object? value, string? numberFormat)
        {
            switch (value)
            {
                case null or DBNull:
                    return "";
                // Written as text, so the number format does not apply
                case Enum or Guid or TimeSpan or DateTimeOffset:
                    return ExcelValueMapper.GetTextForm(value) ?? "";
                case IFormattable formattable when numberFormat is not null:
                    try
                    {
                        return formattable.ToString(numberFormat, CultureInfo.CurrentCulture);
                    }
                    catch (FormatException)
                    {
                        // Excel format codes are not .NET ones (e.g. "dd/mm/yyyy" on a DateOnly): the width
                        // is only an estimate, so measure the plain text instead of aborting the write
                        return value.ToString() ?? "";
                    }
                case double d:
                    return d.ToString("G10", CultureInfo.CurrentCulture);
                case float f:
                    return f.ToString("G7", CultureInfo.CurrentCulture);
                case bool b:
                    return b ? "TRUE" : "FALSE";
                default:
                    return value.ToString() ?? "";
            }
        }
    }
}
