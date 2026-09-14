using FastMember;
using Hector.Collections;
using Hector.Reflection;
using SpreadCheetah;
using SpreadCheetah.Metadata;
using SpreadCheetah.Styling;
using SpreadCheetah.Worksheets;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel
{
    public class ExcelWriter(ExcelWriterOptions options)
    {
        private readonly ExcelWriterOptions _options = options;

        public async Task CreateExcelFileAsync<T>(string sheetName, IReadOnlyCollection<T> data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            PropertyInfo[] properties = typeof(T).GetHierarchicalOrderedPropertyList(propertiesToExclude);
            string[] columnNames = properties.Select(p => p.Name).ToArray();
            TypeAccessor accessor = TypeAccessor.Create(typeof(T));
            Dictionary<Type, string> typeFormatMap = BuildTypeFormatMap(_options);
            ColumnWidthOptions columnWidthOptions = _options.ColumnWidths ?? new ColumnWidthOptions();

            // The number format only depends on each column's declared property type, not on any row's
            // value, so it is computed once per column here rather than once per cell in each pass below.
            string?[] numberFormats = properties.Select(p => ExcelValueMapper.GetNumberFormat(p.PropertyType, typeFormatMap)).ToArray();

            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(stream, BuildSpreadCheetahOptions(_options), ct).ConfigureAwait(false);

            ExcelStyleRegistry styleRegistry = new(spreadsheet);
            WorksheetOptions worksheetOptions = BuildWorksheetOptions(columnNames, properties, data, accessor, numberFormats, columnWidthOptions);

            if (_options.AutoFilterHeader && _options.CreateHeaderRow && columnNames.Length > 0)
            {
                worksheetOptions.AutoFilter = new AutoFilterOptions($"A1:{ColumnLetter(columnNames.Length)}1");
            }

            await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);

            if (_options.CreateHeaderRow)
            {
                ExcelStyle? headerRowStyle = MergeHeaderAndRowStyle(_options.HeaderStyle, _options.RowStyle?.Invoke(1));
                StyleId? headerStyleId = styleRegistry.GetOrAdd(headerRowStyle);
                await spreadsheet.AddHeaderRowAsync(columnNames, headerStyleId, ct).ConfigureAwait(false);
            }

            int rowNumber = _options.CreateHeaderRow ? 1 : 0;

            foreach (T item in data)
            {
                if (item is null)
                {
                    continue;
                }

                rowNumber++;
                ExcelStyle? rowStyle = _options.RowStyle?.Invoke(rowNumber);
                Cell[] cells = new Cell[properties.Length];

                for (int c = 0; c < properties.Length; ++c)
                {
                    object? value = accessor[item, properties[c].Name];

                    if (_options.DetectHyperlinks && ExcelValueMapper.TryGetHyperlink(value, out Uri? uri))
                    {
                        StyleId? linkStyleId = styleRegistry.GetOrAdd(rowStyle, numberFormat: null, isHyperlink: true);
                        cells[c] = ExcelValueMapper.ToHyperlinkCell((string)value!, uri!, linkStyleId);
                    }
                    else
                    {
                        StyleId? cellStyleId = styleRegistry.GetOrAdd(rowStyle, numberFormats[c], isHyperlink: false);
                        cells[c] = ExcelValueMapper.ToCell(value, cellStyleId);
                    }
                }

                await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
        }

        private static WorksheetOptions BuildWorksheetOptions<T>(
            string[] columnNames,
            PropertyInfo[] properties,
            IReadOnlyCollection<T> data,
            TypeAccessor accessor,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions)
        {
            if (columnWidthOptions.Mode == AutoFitMode.None)
            {
                return new WorksheetOptions();
            }

            if (columnWidthOptions.Mode == AutoFitMode.Explicit)
            {
                WorksheetOptions explicitOptions = new();
                ApplyExplicitColumnWidths(explicitOptions, columnNames, columnWidthOptions.ColumnWidths);
                return explicitOptions;
            }

            // Auto / Sample / Exact: a materialised IReadOnlyCollection<T> can always be measured in a
            // single upfront pass, which is already exact - there is no bounded-buffer sampling here and
            // no need for the temp-file + re-zip machinery (that only applies to the streaming overload).
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions);

            for (int c = 0; c < columnNames.Length; ++c)
            {
                accumulator.Observe(c, columnNames[c], numberFormat: null, bold: true);
            }

            foreach (T item in data)
            {
                if (item is null)
                {
                    continue;
                }

                for (int c = 0; c < properties.Length; ++c)
                {
                    object? value = accessor[item, properties[c].Name];
                    accumulator.Observe(c, value, numberFormats[c], bold: false);
                }
            }

            return accumulator.Build(columnNames);
        }

        private static void ApplyExplicitColumnWidths(WorksheetOptions worksheetOptions, IReadOnlyList<string> columnNames, IReadOnlyDictionary<string, double>? columnWidths)
        {
            if (columnWidths is null)
            {
                return;
            }

            for (int i = 0; i < columnNames.Count; ++i)
            {
                if (columnWidths.TryGetValue(columnNames[i], out double width))
                {
                    worksheetOptions.Column(i + 1).Width = width;
                }
            }
        }

        private static ExcelStyle? MergeHeaderAndRowStyle(ExcelStyle? headerStyle, ExcelStyle? rowStyle)
        {
            if (headerStyle is null)
            {
                return rowStyle;
            }

            if (rowStyle is null)
            {
                return headerStyle;
            }

            return new ExcelStyle(
                BackgroundColor: rowStyle.BackgroundColor ?? headerStyle.BackgroundColor,
                FontColor: rowStyle.FontColor ?? headerStyle.FontColor,
                Bold: rowStyle.Bold || headerStyle.Bold,
                Italic: rowStyle.Italic || headerStyle.Italic,
                Underline: rowStyle.Underline || headerStyle.Underline);
        }

        private static Dictionary<Type, string> BuildTypeFormatMap(ExcelWriterOptions options)
        {
            Dictionary<Type, string> map = ExcelWriterHelper.TypeFormatMap.MergeRight(options.TypeFormatMap ?? []);

            if (options.FormatIntegerValues)
            {
                map[typeof(int)] = "###,###,###,###";
                map[typeof(short)] = "###,###,###,###";
            }

            return map;
        }

        private static SpreadCheetahOptions BuildSpreadCheetahOptions(ExcelWriterOptions options) =>
            new()
            {
                DocumentProperties = new DocumentProperties
                {
                    Author = options.Author,
                    Title = options.Title,
                    Subject = options.Subject
                }
            };

        private static string ColumnLetter(int oneBasedColumn)
        {
            string letters = "";
            int n = oneBasedColumn;

            while (n > 0)
            {
                int rem = (n - 1) % 26;
                letters = (char)('A' + rem) + letters;
                n = (n - 1) / 26;
            }

            return letters;
        }

        public async Task CreateExcelFileAsync(string sheetName, DataTable data, Stream stream, string[]? propertiesToExclude = null)
        {
            using ExcelFile excelFile = new(stream, _options);
            DataColumn[] dataColumns = data.Columns.Cast<DataColumn>().ToArray();
            ExcelSheet sheet = excelFile.CreateExcelSheet(sheetName, dataColumns, propertiesToExclude);
            foreach (ExcelCell[] rows in ExcelWriterHelper.CreateExcelCellMatrix(data, propertiesToExclude))
            {
                sheet.WriteRow(rows);
            }
            sheet.Save();
            await excelFile.SaveAsync().ConfigureAwait(false);
        }

        public ExcelFile Open(Stream stream) => new(stream, _options);
    }
}