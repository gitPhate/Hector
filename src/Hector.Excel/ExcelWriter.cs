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
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel
{
    public class ExcelWriter(ExcelWriterOptions options)
    {
        private readonly ExcelWriterOptions _options = options;

        public async Task CreateExcelFileAsync<T>(string sheetName, IReadOnlyCollection<T> data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            (PropertyInfo[] properties, string[] columnNames, TypeAccessor accessor, string?[] numberFormats) = PrepareColumns<T>(propertiesToExclude);
            ColumnWidthOptions columnWidthOptions = _options.ColumnWidths ?? new ColumnWidthOptions();

            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(stream, BuildSpreadCheetahOptions(_options), ct).ConfigureAwait(false);

            ExcelStyleRegistry styleRegistry = new(spreadsheet);
            WorksheetOptions worksheetOptions = BuildWorksheetOptions(columnNames, properties, data, accessor, numberFormats, columnWidthOptions, HasAutoFilter(columnNames, _options));
            ApplyAutoFilter(worksheetOptions, columnNames, _options);

            await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);

            int rowNumber = await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, columnNames, ct).ConfigureAwait(false);

            foreach (T item in data)
            {
                if (item is null)
                {
                    continue;
                }

                rowNumber++;
                Cell[] cells = BuildRow(properties.Length, c => accessor[item!, properties[c].Name], numberFormats, styleRegistry, rowNumber, widthAccumulator: null);
                await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
        }

        public async Task CreateExcelFileAsync<T>(string sheetName, IAsyncEnumerable<T> data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            (PropertyInfo[] properties, string[] columnNames, TypeAccessor accessor, string?[] numberFormats) = PrepareColumns<T>(propertiesToExclude);
            ColumnWidthOptions columnWidthOptions = _options.ColumnWidths ?? new ColumnWidthOptions();

            if (columnWidthOptions.Mode == AutoFitMode.Exact)
            {
                await WriteWithExactWidthsAsync(sheetName, data, stream, properties, columnNames, accessor, numberFormats, columnWidthOptions, ct).ConfigureAwait(false);
                return;
            }

            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(stream, BuildSpreadCheetahOptions(_options), ct).ConfigureAwait(false);
            ExcelStyleRegistry styleRegistry = new(spreadsheet);

            if (columnWidthOptions.Mode is AutoFitMode.None or AutoFitMode.Explicit)
            {
                await WriteWithoutMeasurementAsync(spreadsheet, styleRegistry, sheetName, data, properties, columnNames, accessor, numberFormats, columnWidthOptions, ct).ConfigureAwait(false);
            }
            else
            {
                await WriteWithSampleBufferAsync(spreadsheet, styleRegistry, sheetName, data, properties, columnNames, accessor, numberFormats, columnWidthOptions, ct).ConfigureAwait(false);
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
        }

        private async Task WriteWithExactWidthsAsync<T>(
            string sheetName,
            IAsyncEnumerable<T> data,
            Stream destination,
            PropertyInfo[] properties,
            string[] columnNames,
            TypeAccessor accessor,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            string tempFilePath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

            try
            {
                ColumnWidthAccumulator accumulator;

                using (FileStream tempWriteStream = new(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 4096, FileOptions.Asynchronous))
                {
                    accumulator = await WriteToTempFileAsync(tempWriteStream, sheetName, data, properties, columnNames, accessor, numberFormats, columnWidthOptions, ct).ConfigureAwait(false);
                }

                double[] widths = accumulator.ResolveWidths(columnNames);

                using (FileStream tempReadStream = new(tempFilePath, FileMode.Open, FileAccess.Read, FileShare.None, bufferSize: 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose))
                {
                    await ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(tempReadStream, destination, widths, ct).ConfigureAwait(false);
                }
            }
            finally
            {
                if (File.Exists(tempFilePath))
                {
                    try
                    {
                        File.Delete(tempFilePath);
                    }
                    catch (IOException)
                    {
                        // Best-effort only: FileOptions.DeleteOnClose on the read handle already covers
                        // the common case; this only matters if the write phase itself threw first.
                    }
                }
            }
        }

        private async Task<ColumnWidthAccumulator> WriteToTempFileAsync<T>(
            Stream tempFileStream,
            string sheetName,
            IAsyncEnumerable<T> data,
            PropertyInfo[] properties,
            string[] columnNames,
            TypeAccessor accessor,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(tempFileStream, BuildSpreadCheetahOptions(_options), ct).ConfigureAwait(false);
            ExcelStyleRegistry styleRegistry = new(spreadsheet);
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions, HasAutoFilter(columnNames, _options));

            if (_options.CreateHeaderRow)
            {
                for (int c = 0; c < columnNames.Length; ++c)
                {
                    accumulator.ObserveHeader(c, columnNames[c]);
                }
            }

            // Column widths are not known yet in this temp file - only the re-zip step (ExcelColsXmlRewriter)
            // injects the final <cols>, so this WorksheetOptions deliberately carries no column-width settings.
            WorksheetOptions worksheetOptions = new();
            ApplyAutoFilter(worksheetOptions, columnNames, _options);
            await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);

            int rowNumber = await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, columnNames, ct).ConfigureAwait(false);

            await foreach (T item in data.WithCancellation(ct).ConfigureAwait(false))
            {
                if (item is null)
                {
                    continue;
                }

                rowNumber++;
                Cell[] cells = BuildRow(properties.Length, c => accessor[item!, properties[c].Name], numberFormats, styleRegistry, rowNumber, accumulator);
                await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
            return accumulator;
        }

        private async Task WriteWithoutMeasurementAsync<T>(
            Spreadsheet spreadsheet,
            ExcelStyleRegistry styleRegistry,
            string sheetName,
            IAsyncEnumerable<T> data,
            PropertyInfo[] properties,
            string[] columnNames,
            TypeAccessor accessor,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            WorksheetOptions worksheetOptions = new();

            if (columnWidthOptions.Mode == AutoFitMode.Explicit)
            {
                ApplyExplicitColumnWidths(worksheetOptions, columnNames, columnWidthOptions.ColumnWidths);
            }

            ApplyAutoFilter(worksheetOptions, columnNames, _options);
            await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);

            int rowNumber = await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, columnNames, ct).ConfigureAwait(false);

            await foreach (T item in data.WithCancellation(ct).ConfigureAwait(false))
            {
                if (item is null)
                {
                    continue;
                }

                rowNumber++;
                Cell[] cells = BuildRow(properties.Length, c => accessor[item!, properties[c].Name], numberFormats, styleRegistry, rowNumber, widthAccumulator: null);
                await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
            }
        }

        private async Task WriteWithSampleBufferAsync<T>(
            Spreadsheet spreadsheet,
            ExcelStyleRegistry styleRegistry,
            string sheetName,
            IAsyncEnumerable<T> data,
            PropertyInfo[] properties,
            string[] columnNames,
            TypeAccessor accessor,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions, HasAutoFilter(columnNames, _options));
            List<Cell[]> pending = new(Math.Max(columnWidthOptions.SampleRows, 0));
            bool started = false;

            if (_options.CreateHeaderRow)
            {
                for (int c = 0; c < columnNames.Length; ++c)
                {
                    accumulator.ObserveHeader(c, columnNames[c]);
                }
            }

            async Task StartAsync()
            {
                WorksheetOptions worksheetOptions = accumulator.Build(columnNames);
                ApplyAutoFilter(worksheetOptions, columnNames, _options);
                await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);
                await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, columnNames, ct).ConfigureAwait(false);

                foreach (Cell[] row in pending)
                {
                    await spreadsheet.AddRowAsync(row, ct).ConfigureAwait(false);
                }

                pending.Clear();
                started = true;
            }

            int rowNumber = _options.CreateHeaderRow ? 1 : 0;

            await foreach (T item in data.WithCancellation(ct).ConfigureAwait(false))
            {
                if (item is null)
                {
                    continue;
                }

                rowNumber++;
                Cell[] cells = BuildRow(properties.Length, c => accessor[item!, properties[c].Name], numberFormats, styleRegistry, rowNumber, started ? null : accumulator);

                if (started)
                {
                    await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
                    continue;
                }

                pending.Add(cells);

                if (pending.Count >= columnWidthOptions.SampleRows)
                {
                    await StartAsync().ConfigureAwait(false);
                }
            }

            if (!started)
            {
                await StartAsync().ConfigureAwait(false);
            }
        }

        private (PropertyInfo[] Properties, string[] ColumnNames, TypeAccessor Accessor, string?[] NumberFormats) PrepareColumns<T>(string[]? propertiesToExclude)
        {
            PropertyInfo[] properties = typeof(T).GetHierarchicalOrderedPropertyList(propertiesToExclude);
            string[] columnNames = properties.Select(p => p.Name).ToArray();
            TypeAccessor accessor = TypeAccessor.Create(typeof(T));
            Dictionary<Type, string> typeFormatMap = BuildTypeFormatMap(_options);

            // The number format only depends on each column's declared property type, not on any row's
            // value, so it is computed once per column here rather than once per cell in each write pass.
            string?[] numberFormats = properties.Select(p => ExcelValueMapper.GetNumberFormat(p.PropertyType, typeFormatMap)).ToArray();

            return (properties, columnNames, accessor, numberFormats);
        }

        private (DataColumn[] Columns, string[] ColumnNames, string?[] NumberFormats) PrepareDataTableColumns(DataTable data, string[]? propertiesToExclude)
        {
            HashSet<string> excludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            DataColumn[] columns = data.Columns.Cast<DataColumn>().Where(c => !excludeSet.Contains(c.ColumnName)).ToArray();
            string[] columnNames = columns.Select(c => c.ColumnName).ToArray();
            Dictionary<Type, string> typeFormatMap = BuildTypeFormatMap(_options);

            // DataColumn.DataType is never Nullable<T> itself - DataTable represents nullability via
            // AllowDBNull/DBNull.Value - so GetNumberFormat's Nullable<T>-unwrapping fallback is simply
            // never exercised on this path, which is fine: it is a no-op, not a conflict.
            string?[] numberFormats = columns.Select(c => ExcelValueMapper.GetNumberFormat(c.DataType, typeFormatMap)).ToArray();

            return (columns, columnNames, numberFormats);
        }

        private async Task<int> WriteHeaderIfNeededAsync(Spreadsheet spreadsheet, ExcelStyleRegistry styleRegistry, string[] columnNames, CancellationToken ct)
        {
            if (!_options.CreateHeaderRow)
            {
                return 0;
            }

            ExcelStyle? headerRowStyle = MergeHeaderAndRowStyle(_options.HeaderStyle, _options.RowStyle?.Invoke(1));
            StyleId? headerStyleId = styleRegistry.GetOrAdd(headerRowStyle);
            await spreadsheet.AddHeaderRowAsync(columnNames, headerStyleId, ct).ConfigureAwait(false);
            return 1;
        }

        private Cell[] BuildRow(int columnCount, Func<int, object?> getValue, string?[] numberFormats, ExcelStyleRegistry styleRegistry, int rowNumber, ColumnWidthAccumulator? widthAccumulator)
        {
            ExcelStyle? rowStyle = _options.RowStyle?.Invoke(rowNumber);
            Cell[] cells = new Cell[columnCount];

            for (int c = 0; c < columnCount; ++c)
            {
                object? value = getValue(c);
                widthAccumulator?.Observe(c, value, numberFormats[c], bold: false);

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

            return cells;
        }

        private static WorksheetOptions BuildWorksheetOptions<T>(
            string[] columnNames,
            PropertyInfo[] properties,
            IReadOnlyCollection<T> data,
            TypeAccessor accessor,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions,
            bool reserveAutoFilterButton)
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
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions, reserveAutoFilterButton);

            for (int c = 0; c < columnNames.Length; ++c)
            {
                accumulator.ObserveHeader(c, columnNames[c]);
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

        private static WorksheetOptions BuildWorksheetOptions(
            string[] columnNames,
            DataColumn[] columns,
            DataTable data,
            string?[] numberFormats,
            ColumnWidthOptions columnWidthOptions,
            bool reserveAutoFilterButton)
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

            // A DataTable is already fully materialised, exactly like IReadOnlyCollection<T> above: two-pass
            // measurement is exact and flat-memory, with no need for the streaming overload's sample buffer.
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions, reserveAutoFilterButton);

            for (int c = 0; c < columnNames.Length; ++c)
            {
                accumulator.ObserveHeader(c, columnNames[c]);
            }

            foreach (DataRow row in data.Rows)
            {
                for (int c = 0; c < columns.Length; ++c)
                {
                    accumulator.Observe(c, row[columns[c]], numberFormats[c], bold: false);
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

        private static void ApplyAutoFilter(WorksheetOptions worksheetOptions, string[] columnNames, ExcelWriterOptions options)
        {
            if (HasAutoFilter(columnNames, options))
            {
                worksheetOptions.AutoFilter = new AutoFilterOptions($"A1:{ColumnLetter(columnNames.Length)}1");
            }
        }

        private static bool HasAutoFilter(string[] columnNames, ExcelWriterOptions options) =>
            options.AutoFilterHeader && options.CreateHeaderRow && columnNames.Length > 0;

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

        public async Task CreateExcelFileAsync(string sheetName, DataTable data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            (DataColumn[] columns, string[] columnNames, string?[] numberFormats) = PrepareDataTableColumns(data, propertiesToExclude);
            ColumnWidthOptions columnWidthOptions = _options.ColumnWidths ?? new ColumnWidthOptions();

            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(stream, BuildSpreadCheetahOptions(_options), ct).ConfigureAwait(false);

            ExcelStyleRegistry styleRegistry = new(spreadsheet);
            WorksheetOptions worksheetOptions = BuildWorksheetOptions(columnNames, columns, data, numberFormats, columnWidthOptions, HasAutoFilter(columnNames, _options));
            ApplyAutoFilter(worksheetOptions, columnNames, _options);

            await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);

            int rowNumber = await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, columnNames, ct).ConfigureAwait(false);

            foreach (DataRow row in data.Rows)
            {
                rowNumber++;
                Cell[] cells = BuildRow(columns.Length, c => row[columns[c]], numberFormats, styleRegistry, rowNumber, widthAccumulator: null);
                await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
        }
    }
}
