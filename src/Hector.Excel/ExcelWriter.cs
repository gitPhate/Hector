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
        private readonly Dictionary<Type, string> _typeFormatMap = BuildTypeFormatMap(options);

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public async Task CreateExcelFileAsync<T>(string sheetName, T[] data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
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

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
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

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public async Task CreateExcelFileAsync(string sheetName, DataTable data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            (DataColumn[] columns, string[] columnNames, string?[] numberFormats) = PrepareColumns(data, propertiesToExclude);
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

                using FileStream tempReadStream = new(tempFilePath, FileMode.Open, FileAccess.Read, FileShare.None, bufferSize: 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                await ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(tempReadStream, destination, widths, ct).ConfigureAwait(false);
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
                    accumulator.ObserveHeader(c, columnNames[c], HeaderBold);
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
                    accumulator.ObserveHeader(c, columnNames[c], HeaderBold);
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
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<T>(propertiesToExclude);
            PropertyInfo[] properties = columns.Select(c => c.Property).ToArray();
            string[] columnNames = columns.Select(c => c.ColumnName).ToArray();
            TypeAccessor accessor = TypeAccessor.Create(typeof(T));

            // The number format only depends on each column's declared property type, not on any row's
            // value, so it is computed once per column here rather than once per cell in each write pass.
            string?[] numberFormats = properties.Select(p => ExcelValueMapper.GetNumberFormat(p.PropertyType, _typeFormatMap)).ToArray();

            return (properties, columnNames, accessor, numberFormats);
        }

        private (DataColumn[] Columns, string[] ColumnNames, string?[] NumberFormats) PrepareColumns(DataTable data, string[]? propertiesToExclude)
        {
            HashSet<string> excludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            DataColumn[] columns = data.Columns.Cast<DataColumn>().Where(c => !excludeSet.Contains(c.ColumnName)).ToArray();
            string[] columnNames = columns.Select(c => c.ColumnName).ToArray();
            // DataColumn.DataType is never Nullable<T> itself - DataTable represents nullability via
            // AllowDBNull/DBNull.Value - so GetNumberFormat's Nullable<T>-unwrapping fallback is simply
            // never exercised on this path, which is fine: it is a no-op, not a conflict.
            string?[] numberFormats = columns.Select(c => ExcelValueMapper.GetNumberFormat(c.DataType, _typeFormatMap)).ToArray();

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

        // Declared-type formats are precomputed per column. A column declared as object gets none, so its
        // format comes from each value's runtime type, as it did before the precompute.
        private string? ResolveNumberFormat(string?[] numberFormats, int column, object? value) =>
            numberFormats[column] ?? (value is null ? null : ExcelValueMapper.GetNumberFormat(value.GetType(), _typeFormatMap));

        private Cell[] BuildRow(int columnCount, Func<int, object?> getValue, string?[] numberFormats, ExcelStyleRegistry styleRegistry, int rowNumber, ColumnWidthAccumulator? widthAccumulator)
        {
            ExcelStyle? rowStyle = _options.RowStyle?.Invoke(rowNumber);
            Cell[] cells = new Cell[columnCount];

            for (int c = 0; c < columnCount; ++c)
            {
                object? value = getValue(c);
                string? numberFormat = ResolveNumberFormat(numberFormats, c, value);
                widthAccumulator?.Observe(c, value, numberFormat, bold: false);

                if (_options.DetectHyperlinks && ExcelValueMapper.TryGetHyperlink(value, out Uri? uri))
                {
                    StyleId? linkStyleId = styleRegistry.GetOrAdd(rowStyle, numberFormat: null, isHyperlink: true);
                    cells[c] = ExcelValueMapper.ToHyperlinkCell((string)value!, uri!, linkStyleId);
                }
                else
                {
                    StyleId? cellStyleId = styleRegistry.GetOrAdd(rowStyle, numberFormat, isHyperlink: false);
                    cells[c] = ExcelValueMapper.ToCell(value, cellStyleId);
                }
            }

            return cells;
        }

        private WorksheetOptions BuildWorksheetOptions<T>(
            string[] columnNames,
            PropertyInfo[] properties,
            T[] data,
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

            // Auto / Sample / Exact: a materialised T[] can always be measured in a
            // single upfront pass, which is already exact - there is no bounded-buffer sampling here and
            // no need for the temp-file + re-zip machinery (that only applies to the streaming overload).
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions, reserveAutoFilterButton);

            for (int c = 0; c < columnNames.Length; ++c)
            {
                accumulator.ObserveHeader(c, columnNames[c], HeaderBold);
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
                    accumulator.Observe(c, value, ResolveNumberFormat(numberFormats, c, value), bold: false);
                }
            }

            return accumulator.Build(columnNames);
        }

        private WorksheetOptions BuildWorksheetOptions(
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

            // A DataTable is already fully materialised, exactly like the T[] above: two-pass
            // measurement is exact and flat-memory, with no need for the streaming overload's sample buffer.
            ColumnWidthAccumulator accumulator = new(columnNames.Length, columnWidthOptions, reserveAutoFilterButton);

            for (int c = 0; c < columnNames.Length; ++c)
            {
                accumulator.ObserveHeader(c, columnNames[c], HeaderBold);
            }

            foreach (DataRow row in data.Rows)
            {
                for (int c = 0; c < columns.Length; ++c)
                {
                    object? value = row[columns[c]];
                    accumulator.Observe(c, value, ResolveNumberFormat(numberFormats, c, value), bold: false);
                }
            }

            return accumulator.Build(columnNames);
        }

        private static void ApplyExplicitColumnWidths(WorksheetOptions worksheetOptions, string[] columnNames, IReadOnlyDictionary<string, double>? columnWidths)
        {
            if (columnWidths is null)
            {
                return;
            }

            for (int i = 0; i < columnNames.Length; ++i)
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

        // The header cell is styled with the merged header/row style, so its measured weight must follow that too
        private bool HeaderBold => MergeHeaderAndRowStyle(_options.HeaderStyle, _options.RowStyle?.Invoke(1))?.Bold ?? false;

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
                Underline: rowStyle.Underline || headerStyle.Underline,
                WrapText: rowStyle.WrapText || headerStyle.WrapText,
                HorizontalAlignment: rowStyle.HorizontalAlignment ?? headerStyle.HorizontalAlignment);
        }

        private static readonly Dictionary<Type, string> DefaultTypeFormatMap =
            new()
            {
                { typeof(decimal), "#,##0.00" },
                { typeof(DateTime), "yyyy-MM-dd" },
                { typeof(DateTime?), "yyyy-MM-dd" },
#if NET6_0_OR_GREATER
                { typeof(DateOnly), "yyyy-MM-dd" },
                { typeof(TimeOnly), "HH:mm:ss" },
#endif
            };

        private const string IntegerFormat = "#,##0";

        private static readonly Type[] IntegerTypes =
            [typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong)];

        private static Dictionary<Type, string> BuildTypeFormatMap(ExcelWriterOptions options)
        {
            Dictionary<Type, string> map = DefaultTypeFormatMap.MergeRight(options.TypeFormatMap ?? []);

            if (options.FormatIntegerValues)
            {
                // An explicit TypeFormatMap entry is more specific than the global flag, so it wins
                foreach (Type integerType in IntegerTypes)
                {
                    if (options.TypeFormatMap?.ContainsKey(integerType) != true)
                    {
                        map[integerType] = IntegerFormat;
                    }
                }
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
    }
}
