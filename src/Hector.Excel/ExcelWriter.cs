using FastMember;
using Hector.Collections;
using SpreadCheetah;
using SpreadCheetah.Metadata;
using SpreadCheetah.Styling;
using SpreadCheetah.Worksheets;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel
{
    /// <summary>Writes rows into an xlsx workbook.</summary>
    /// <remarks>
    /// Excel keeps only 15 significant digits in a numeric cell. A <c>decimal</c>, <c>long</c> or <c>ulong</c> with more of
    /// them is never written rounded: the write throws <see cref="InvalidOperationException"/>, unless
    /// <see cref="ExcelWriterOptions.WriteHighPrecisionNumbersAsText"/> is set, in which case the value is written as text and
    /// <see cref="ExcelReader"/> reads it back unchanged. This also applies to computed values such as <c>1m / 3m</c>: round
    /// them before writing to keep them numeric. <c>float</c> and <c>double</c> values are not checked.
    /// <para>A write that throws may leave the destination stream partly written: discard what it holds.</para>
    /// </remarks>
    public class ExcelWriter(ExcelWriterOptions options)
    {
        private readonly ExcelWriterOptions _options = options ?? throw new ArgumentNullException(nameof(options));
        private readonly Dictionary<Type, string> _numberFormatMap = BuildNumberFormatMap(options);
        private readonly ColumnWidthOptions _columnWidthOptions = ValidateColumnWidths(options.ColumnWidths ?? new ColumnWidthOptions());

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public Task CreateExcelFileAsync<T>(string sheetName, T[] data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheetName);
            return CreateExcelFileAsync([new ExcelArraySheet<T>(sheetName, data, propertiesToExclude)], stream, ct);
        }

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public Task CreateExcelFileAsync<T>(string sheetName, IAsyncEnumerable<T> data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheetName);
            return CreateExcelFileAsync([new ExcelAsyncSheet<T>(sheetName, data, propertiesToExclude)], stream, ct);
        }

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public Task CreateExcelFileAsync(string sheetName, string[] columnNames, IAsyncEnumerable<object?[]> rows, Stream stream, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheetName);
            return CreateExcelFileAsync([new ExcelAsyncSheet(sheetName, columnNames, rows)], stream, ct);
        }

        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public Task CreateExcelFileAsync(string sheetName, DataTable data, Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheetName);
            return CreateExcelFileAsync([new ExcelDataTableSheet(sheetName, data, propertiesToExclude)], stream, ct);
        }

        /// <summary>
        /// Writes one worksheet per entry of <paramref name="sheets"/>, in order, into a single workbook.
        /// The writer options apply to every sheet.
        /// </summary>
        /// <remarks>
        /// <paramref name="stream"/> must support synchronous writes: the underlying zip writer flushes synchronously on dispose.
        /// Async-only streams (e.g. ASP.NET Core <c>Response.Body</c> with <c>AllowSynchronousIO = false</c>) are not supported
        /// and produce a truncated file; pass a buffering stream instead.
        /// </remarks>
        public async Task CreateExcelFileAsync(ExcelSheet[] sheets, Stream stream, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheets);
            ArgumentNullException.ThrowIfNull(stream);

            if (sheets.Length == 0)
            {
                throw new ArgumentException("At least one sheet is required: a workbook without worksheets is not a valid xlsx file.", nameof(sheets));
            }

            if (sheets.Any(s => s is null))
            {
                throw new ArgumentException("The sheet list must not contain null entries.", nameof(sheets));
            }

            string[] sheetNames = sheets.Select(s => s.Name).ToArray();
            ExcelSheetName.ValidateAll(sheetNames, nameof(sheets));

            ExcelRowSource[] sources = sheets.Select(s => s.CreateSource(this)).ToArray();

            for (int i = 0; i < sources.Length; ++i)
            {
                EnsureColumnsFit(sources[i].ColumnCount, sheetNames[i]);
            }

            if (sources.Any(source => NeedsDeferredExactWidths(source, _columnWidthOptions)))
            {
                await WriteWithExactWidthsAsync(sheetNames, sources, stream, _columnWidthOptions, ct).ConfigureAwait(false);
                return;
            }

            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(stream, BuildSpreadCheetahOptions(_options), ct).ConfigureAwait(false);
            ExcelStyleRegistry styleRegistry = new(spreadsheet);

            for (int i = 0; i < sources.Length; ++i)
            {
                await WriteSheetAsync(spreadsheet, styleRegistry, sheetNames[i], sources[i], _columnWidthOptions, ct).ConfigureAwait(false);
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
        }

        internal ExcelRowSource CreateArraySource<T>(T[] data, string[]? propertiesToExclude)
        {
            (PropertyInfo[] properties, string[] columnNames, TypeAccessor[] accessors, string?[] numberFormats) = PrepareColumns<T>(propertiesToExclude);
            return new ArrayRowSource<T>(data, properties, accessors, columnNames, numberFormats);
        }

        internal ExcelRowSource CreateAsyncSource<T>(IAsyncEnumerable<T> data, string[]? propertiesToExclude)
        {
            (PropertyInfo[] properties, string[] columnNames, TypeAccessor[] accessors, string?[] numberFormats) = PrepareColumns<T>(propertiesToExclude);
            return new AsyncRowSource<T>(data, properties, accessors, columnNames, numberFormats);
        }

        internal ExcelRowSource CreateUntypedAsyncSource(string[] columnNames, IAsyncEnumerable<object?[]> rows) =>
            new UntypedAsyncRowSource(rows, columnNames);

        internal ExcelRowSource CreateDataTableSource(DataTable data, string[]? propertiesToExclude)
        {
            (DataColumn[] columns, string[] columnNames, string?[] numberFormats) = PrepareColumns(data, propertiesToExclude);
            return new DataTableRowSource(data, columns, columnNames, numberFormats);
        }

        // The size of a worksheet. A larger one falls outside the format, and SpreadCheetah writes it without complaint.
        private const int MaxRows = 1_048_576;
        private const int MaxColumns = 16_384;

        private static void EnsureColumnsFit(int columnCount, string sheetName)
        {
            if (columnCount > MaxColumns)
            {
                throw new InvalidOperationException($"Sheet '{sheetName}' has {columnCount} columns; Excel allows at most {MaxColumns}.");
            }
        }

        private static void EnsureRowFits(int rowNumber, string sheetName)
        {
            if (rowNumber > MaxRows)
            {
                throw new InvalidOperationException($"Sheet '{sheetName}' has too many rows; Excel allows at most {MaxRows}, header row included.");
            }
        }

        // A source that cannot be read twice can only get exact widths from a finished temp file, whose <cols> is patched in afterwards.
        private static bool NeedsDeferredExactWidths(ExcelRowSource source, ColumnWidthOptions columnWidthOptions) =>
            columnWidthOptions.Mode == AutoFitMode.Exact && !source.CanEnumerateTwice;

        private async Task WriteSheetAsync(
            Spreadsheet spreadsheet,
            ExcelStyleRegistry styleRegistry,
            string sheetName,
            ExcelRowSource source,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            bool measuresWidths = columnWidthOptions.Mode is not (AutoFitMode.None or AutoFitMode.Explicit);

            if (measuresWidths && !source.CanEnumerateTwice)
            {
                await WriteWithSampleBufferAsync(spreadsheet, styleRegistry, sheetName, source, columnWidthOptions, ct).ConfigureAwait(false);
                return;
            }

            WorksheetOptions worksheetOptions = await BuildWorksheetOptionsAsync(source, columnWidthOptions, ct).ConfigureAwait(false);
            await WriteWorksheetAsync(spreadsheet, styleRegistry, sheetName, source, worksheetOptions, widthAccumulator: null, ct).ConfigureAwait(false);
        }

        private async Task WriteWorksheetAsync(
            Spreadsheet spreadsheet,
            ExcelStyleRegistry styleRegistry,
            string sheetName,
            ExcelRowSource source,
            WorksheetOptions worksheetOptions,
            ColumnWidthAccumulator? widthAccumulator,
            CancellationToken ct)
        {
            ApplyAutoFilter(worksheetOptions, source.ColumnNames, _options);
            await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);

            int rowNumber = await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, source.ColumnNames, ct).ConfigureAwait(false);
            await WriteRowsAsync(spreadsheet, styleRegistry, sheetName, source, rowNumber, widthAccumulator, ct).ConfigureAwait(false);
        }

        private async Task WriteWithExactWidthsAsync(
            string[] sheetNames,
            ExcelRowSource[] sources,
            Stream destination,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            string tempFilePath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

            try
            {
                ColumnWidthAccumulator?[] accumulators;

                using (FileStream tempWriteStream = new(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None, ExcelColsXmlRewriter.DefaultBufferSize, FileOptions.Asynchronous))
                {
                    accumulators = await WriteToTempFileAsync(tempWriteStream, sheetNames, sources, columnWidthOptions, ct).ConfigureAwait(false);
                }

                // Only the sheets measured in the temp pass get their <cols> patched; the others were written final.
                double[]?[] widthsPerSheet = new double[]?[sources.Length];

                for (int i = 0; i < sources.Length; ++i)
                {
                    widthsPerSheet[i] = accumulators[i]?.ResolveWidths(sources[i].ColumnNames);
                }

                using FileStream tempReadStream = new(tempFilePath, FileMode.Open, FileAccess.Read, FileShare.None, ExcelColsXmlRewriter.DefaultBufferSize, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                await ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(tempReadStream, destination, widthsPerSheet, ct).ConfigureAwait(false);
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

        private async Task<ColumnWidthAccumulator?[]> WriteToTempFileAsync(
            Stream tempFileStream,
            string[] sheetNames,
            ExcelRowSource[] sources,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            await using Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(tempFileStream, BuildSpreadCheetahOptions(_options, isScratchFile: true), ct).ConfigureAwait(false);
            ExcelStyleRegistry styleRegistry = new(spreadsheet);
            ColumnWidthAccumulator?[] accumulators = new ColumnWidthAccumulator?[sources.Length];

            for (int i = 0; i < sources.Length; ++i)
            {
                ExcelRowSource source = sources[i];

                if (!NeedsDeferredExactWidths(source, columnWidthOptions))
                {
                    await WriteSheetAsync(spreadsheet, styleRegistry, sheetNames[i], source, columnWidthOptions, ct).ConfigureAwait(false);
                    continue;
                }

                ColumnWidthAccumulator accumulator = CreateAccumulator(source, columnWidthOptions);

                // Column widths are not known yet in this temp file - only the re-zip step (ExcelColsXmlRewriter)
                // injects the final <cols>, so this WorksheetOptions deliberately carries no column-width settings.
                await WriteWorksheetAsync(spreadsheet, styleRegistry, sheetNames[i], source, new WorksheetOptions(), accumulator, ct).ConfigureAwait(false);
                accumulators[i] = accumulator;
            }

            await spreadsheet.FinishAsync(ct).ConfigureAwait(false);
            return accumulators;
        }

        private async Task WriteWithSampleBufferAsync(
            Spreadsheet spreadsheet,
            ExcelStyleRegistry styleRegistry,
            string sheetName,
            ExcelRowSource source,
            ColumnWidthOptions columnWidthOptions,
            CancellationToken ct)
        {
            ColumnWidthAccumulator accumulator = CreateAccumulator(source, columnWidthOptions);
            List<Cell[]> pending = new(columnWidthOptions.SampleRows);
            bool started = false;

            async Task StartAsync()
            {
                WorksheetOptions worksheetOptions = accumulator.Build(source.ColumnNames);
                ApplyAutoFilter(worksheetOptions, source.ColumnNames, _options);
                await spreadsheet.StartWorksheetAsync(sheetName, worksheetOptions, ct).ConfigureAwait(false);
                await WriteHeaderIfNeededAsync(spreadsheet, styleRegistry, source.ColumnNames, ct).ConfigureAwait(false);

                foreach (Cell[] row in pending)
                {
                    await spreadsheet.AddRowAsync(row, ct).ConfigureAwait(false);
                }

                pending.Clear();
                started = true;
            }

            int rowNumber = _options.CreateHeaderRow ? 1 : 0;

            await foreach (object?[] values in source.ReadRowsAsync(ct).ConfigureAwait(false))
            {
                EnsureRowFits(++rowNumber, sheetName);
                Cell[] cells = BuildRow(values, source.ColumnNames, source.NumberFormats, styleRegistry, rowNumber, started ? null : accumulator);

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

        private async Task WriteRowsAsync(
            Spreadsheet spreadsheet,
            ExcelStyleRegistry styleRegistry,
            string sheetName,
            ExcelRowSource source,
            int rowNumber,
            ColumnWidthAccumulator? widthAccumulator,
            CancellationToken ct)
        {
            await foreach (object?[] values in source.ReadRowsAsync(ct).ConfigureAwait(false))
            {
                EnsureRowFits(++rowNumber, sheetName);
                Cell[] cells = BuildRow(values, source.ColumnNames, source.NumberFormats, styleRegistry, rowNumber, widthAccumulator);
                await spreadsheet.AddRowAsync(cells, ct).ConfigureAwait(false);
            }
        }

        private (PropertyInfo[] Properties, string[] ColumnNames, TypeAccessor[] Accessors, string?[] NumberFormats) PrepareColumns<T>(string[]? propertiesToExclude)
        {
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<T>(propertiesToExclude);
            PropertyInfo[] properties = columns.Select(c => c.Property).ToArray();

            PropertyInfo? unreadable = properties.FirstOrDefault(p => p.GetMethod?.IsPublic != true);
            if (unreadable is not null)
            {
                throw new NotSupportedException($"Property '{unreadable.Name}' has no public getter, so it cannot be written: leave it out with {nameof(propertiesToExclude)}");
            }

            string[] columnNames = columns.Select(c => c.ColumnName).ToArray();
            TypeAccessor[] accessors = properties.Select(p => TypeAccessor.Create(p.DeclaringType!)).ToArray();

            // The number format only depends on each column's declared property type, not on any row's
            // value, so it is computed once per column here rather than once per cell in each write pass.
            string?[] numberFormats = properties.Select(p => ExcelValueMapper.GetNumberFormat(p.PropertyType, _numberFormatMap)).ToArray();

            return (properties, columnNames, accessors, numberFormats);
        }

        private (DataColumn[] Columns, string[] ColumnNames, string?[] NumberFormats) PrepareColumns(DataTable data, string[]? propertiesToExclude)
        {
            HashSet<string> excludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            DataColumn[] columns = data.Columns.Cast<DataColumn>().Where(c => !excludeSet.Contains(c.ColumnName)).ToArray();
            string[] columnNames = columns.Select(c => c.ColumnName).ToArray();
            // DataColumn.DataType is never Nullable<T> itself - DataTable represents nullability via
            // AllowDBNull/DBNull.Value - so GetNumberFormat's Nullable<T>-unwrapping fallback is simply
            // never exercised on this path, which is fine: it is a no-op, not a conflict.
            string?[] numberFormats = columns.Select(c => ExcelValueMapper.GetNumberFormat(c.DataType, _numberFormatMap)).ToArray();

            return (columns, columnNames, numberFormats);
        }

        private async Task<int> WriteHeaderIfNeededAsync(Spreadsheet spreadsheet, ExcelStyleRegistry styleRegistry, string[] columnNames, CancellationToken ct)
        {
            if (!_options.CreateHeaderRow)
            {
                return 0;
            }

            foreach (string columnName in columnNames)
            {
                ExcelValueMapper.EnsureCellTextFits(columnName, columnName, rowNumber: 1);
            }

            ExcelStyle? headerRowStyle = MergeHeaderAndRowStyle(_options.HeaderStyle, _options.RowStyle?.Invoke(1));

            if (_options.CellStyle is null)
            {
                StyleId? headerStyleId = styleRegistry.GetOrAdd(headerRowStyle);
                await spreadsheet.AddHeaderRowAsync(columnNames, headerStyleId, ct).ConfigureAwait(false);
                return 1;
            }

            object?[] headerValues = [.. columnNames];
            Cell[] headerCells = new Cell[columnNames.Length];

            for (int c = 0; c < columnNames.Length; ++c)
            {
                StyleId? styleId = styleRegistry.GetOrAdd(ResolveCellStyle(headerRowStyle, rowNumber: 1, c, headerValues));
                headerCells[c] = new Cell(columnNames[c], styleId);
            }

            await spreadsheet.AddRowAsync(headerCells, ct).ConfigureAwait(false);
            return 1;
        }

        // Declared-type formats are precomputed per column. A column declared as object gets none, so its
        // format comes from each value's runtime type, as it did before the precompute.
        // A number written as text gets none either, so its column is measured on all its digits.
        private string? ResolveNumberFormat(string?[] numberFormats, int column, object? value, bool isHighPrecision) =>
            isHighPrecision
                ? null
                : numberFormats[column] ?? (value is null ? null : ExcelValueMapper.GetNumberFormat(value.GetType(), _numberFormatMap));

        private Cell[] BuildRow(object?[] values, string[] columnNames, string?[] numberFormats, ExcelStyleRegistry styleRegistry, int rowNumber, ColumnWidthAccumulator? widthAccumulator)
        {
            ExcelStyle? rowStyle = _options.RowStyle?.Invoke(rowNumber);
            Cell[] cells = new Cell[values.Length];

            for (int c = 0; c < values.Length; ++c)
            {
                object? value = values[c];

                if (value is string text)
                {
                    ExcelValueMapper.EnsureCellTextFits(text, columnNames[c], rowNumber);
                }

                bool isHighPrecision = ExcelValueMapper.ExceedsNumericPrecision(value);
                string? numberFormat = ResolveNumberFormat(numberFormats, c, value, isHighPrecision);
                ExcelStyle? cellStyle = ResolveCellStyle(rowStyle, rowNumber, c, values);
                widthAccumulator?.Observe(c, value, numberFormat, cellStyle?.Bold ?? false);

                if (_options.DetectHyperlinks && ExcelValueMapper.TryGetHyperlink(value, out Uri? uri))
                {
                    StyleId? linkStyleId = styleRegistry.GetOrAdd(cellStyle, numberFormat: null, isHyperlink: true);
                    cells[c] = ExcelValueMapper.ToHyperlinkCell((string)value!, uri!, linkStyleId);
                }
                else
                {
                    StyleId? cellStyleId = styleRegistry.GetOrAdd(cellStyle, numberFormat, isHyperlink: false);
                    cells[c] = isHighPrecision
                        ? ToHighPrecisionCell(value!, columnNames[c], rowNumber, cellStyleId)
                        : ExcelValueMapper.ToCell(value, cellStyleId);
                }
            }

            return cells;
        }

        private Cell ToHighPrecisionCell(object value, string columnName, int rowNumber, StyleId? styleId)
        {
            if (!_options.WriteHighPrecisionNumbersAsText)
            {
                throw new InvalidOperationException(
                    $"The number in column '{columnName}', row {rowNumber} has more than {ExcelValueMapper.MaxSignificantDigits} significant digits, which Excel cannot hold exactly. Round it, or set {nameof(ExcelWriterOptions.WriteHighPrecisionNumbersAsText)} to write it as text.");
            }

            return ExcelValueMapper.ToCell(Convert.ToString(value, CultureInfo.InvariantCulture), styleId);
        }

        private ColumnWidthAccumulator CreateAccumulator(ExcelRowSource source, ColumnWidthOptions columnWidthOptions)
        {
            ColumnWidthAccumulator accumulator = new(source.ColumnCount, columnWidthOptions, HasAutoFilter(source.ColumnNames, _options));

            if (_options.CreateHeaderRow)
            {
                object?[] headerValues = [.. source.ColumnNames];
                ExcelStyle? headerRowStyle = MergeHeaderAndRowStyle(_options.HeaderStyle, _options.RowStyle?.Invoke(1));

                for (int c = 0; c < source.ColumnCount; ++c)
                {
                    accumulator.ObserveHeader(c, source.ColumnNames[c], ResolveCellStyle(headerRowStyle, rowNumber: 1, c, headerValues)?.Bold ?? false);
                }
            }

            return accumulator;
        }

        private async Task<WorksheetOptions> BuildWorksheetOptionsAsync(ExcelRowSource source, ColumnWidthOptions columnWidthOptions, CancellationToken ct)
        {
            if (columnWidthOptions.Mode == AutoFitMode.None)
            {
                return new WorksheetOptions();
            }

            if (columnWidthOptions.Mode == AutoFitMode.Explicit)
            {
                WorksheetOptions explicitOptions = new();
                ApplyExplicitColumnWidths(explicitOptions, source.ColumnNames, columnWidthOptions.ColumnWidths);
                return explicitOptions;
            }

            // Sample / Exact on a source that can be read twice: measure upfront in a separate pass, over
            // the first SampleRows rows (Sample) or all of them (Exact). No need for the temp-file + re-zip
            // machinery (that only applies to streaming sources).
            ColumnWidthAccumulator accumulator = CreateAccumulator(source, columnWidthOptions);

            int rowNumber = _options.CreateHeaderRow ? 1 : 0;
            int firstRowNumber = rowNumber;

            await foreach (object?[] values in source.ReadRowsAsync(ct).ConfigureAwait(false))
            {
                if (columnWidthOptions.Mode == AutoFitMode.Sample && rowNumber - firstRowNumber >= columnWidthOptions.SampleRows)
                {
                    break;
                }

                rowNumber++;
                ExcelStyle? rowStyle = _options.RowStyle?.Invoke(rowNumber);

                for (int c = 0; c < values.Length; ++c)
                {
                    bool bold = ResolveCellStyle(rowStyle, rowNumber, c, values)?.Bold ?? false;
                    accumulator.Observe(c, values[c], ResolveNumberFormat(source.NumberFormats, c, values[c], ExcelValueMapper.ExceedsNumericPrecision(values[c])), bold);
                }
            }

            return accumulator.Build(source.ColumnNames);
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

        // CellStyle is merged on top of the row (or merged header/row) style; the cell's measured weight must follow it too
        private ExcelStyle? ResolveCellStyle(ExcelStyle? rowStyle, int rowNumber, int column, object?[] values) =>
            _options.CellStyle is null
                ? rowStyle
                : MergeHeaderAndRowStyle(rowStyle, _options.CellStyle(rowNumber, column, values));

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

        private static readonly Dictionary<Type, string> DefaultNumberFormatMap =
            new()
            {
                { typeof(decimal), "#,##0.00" },
                { typeof(DateTime), "yyyy-MM-dd" },
                { typeof(DateOnly), "yyyy-MM-dd" },
                { typeof(TimeOnly), "HH:mm:ss" },
            };

        private const string IntegerFormat = "#,##0";

        private static readonly Type[] IntegerTypes =
            [typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong)];

        // Excel's widest column, which SpreadCheetah enforces too but only once the write has started
        private const double MaxColumnWidth = 255;

        private static ColumnWidthOptions ValidateColumnWidths(ColumnWidthOptions options)
        {
            static bool IsColumnWidth(double width) => width is >= 0 and <= MaxColumnWidth;

            if (!IsColumnWidth(options.MinWidth) || options.MinWidth > options.MaxWidth)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MinWidth), options.MinWidth, $"MinWidth must be between 0 and {MaxColumnWidth}, and not greater than MaxWidth.");
            }

            if (!IsColumnWidth(options.MaxWidth))
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxWidth), options.MaxWidth, $"MaxWidth must be between 0 and {MaxColumnWidth}.");
            }

            if (!double.IsFinite(options.Padding) || options.Padding < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options.Padding), options.Padding, "Padding must be a finite number, 0 or greater.");
            }

            if (options.SampleRows < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(options.SampleRows), options.SampleRows, "SampleRows must be at least 1.");
            }

            if (options.ColumnWidths is not null && !options.ColumnWidths.Values.All(IsColumnWidth))
            {
                throw new ArgumentOutOfRangeException(nameof(options.ColumnWidths), $"Every column width must be between 0 and {MaxColumnWidth}.");
            }

            return options;
        }

        private static Dictionary<Type, string> BuildNumberFormatMap(ExcelWriterOptions options)
        {
            Dictionary<Type, string> map = DefaultNumberFormatMap.MergeRight(options.NumberFormatMap ?? []);

            if (options.FormatIntegerValues)
            {
                // An explicit NumberFormatMap entry is more specific than the global flag, so it wins
                foreach (Type integerType in IntegerTypes)
                {
                    if (options.NumberFormatMap?.ContainsKey(integerType) != true)
                    {
                        map[integerType] = IntegerFormat;
                    }
                }
            }

            return map;
        }

        private static SpreadCheetahOptions BuildSpreadCheetahOptions(ExcelWriterOptions options, bool isScratchFile = false) =>
            new()
            {
                DocumentProperties = new DocumentProperties
                {
                    Author = options.Author,
                    Title = options.Title,
                    Subject = options.Subject
                },
                // The Exact-mode temp file is decompressed and rezipped right away, so spend no effort compressing it.
                CompressionLevel = isScratchFile ? SpreadCheetahCompressionLevel.Fastest : SpreadCheetahCompressionLevel.Optimal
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
