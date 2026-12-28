using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;
using static Hector.Excel.Tests.Fixtures.Workbooks;

namespace Hector.Excel.Tests
{
    public class ExcelColumnWidthModesShould
    {
        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        const string Narrow = "a";
        static readonly string Wide = new('x', 40);

        public static IEnumerable<object[]> EverySource() =>
            Enum.GetValues(typeof(RowSource)).Cast<RowSource>().Select(source => new object[] { source });

        public static IEnumerable<object[]> EverySourceAndMeasuredMode() =>
            from source in Enum.GetValues(typeof(RowSource)).Cast<RowSource>()
            from mode in new[] { AutoFitMode.Sample, AutoFitMode.Exact }
            select new object[] { source, mode };

        static IEnumerable<object[]> EverySourceAndWideRowIndex(int[] wideRowIndexes) =>
            from source in Enum.GetValues(typeof(RowSource)).Cast<RowSource>()
            from index in wideRowIndexes
            select new object[] { source, index };

        public static IEnumerable<object[]> SampleWindowHits() => EverySourceAndWideRowIndex([0, 1]);

        public static IEnumerable<object[]> SampleWindowMisses() => EverySourceAndWideRowIndex([2, 3]);

        public static IEnumerable<object[]> EverySourceAndEveryWideRowIndex() => EverySourceAndWideRowIndex([0, 1, 2, 3]);

        // ---------------------------------------------------------------- None

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_NoColumnWidthOptions_LeavesWidthsToExcel(RowSource source)
        {
            // Arrange: the default mode is None, even with very wide content
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Wide }];

            // Act
            using MemoryStream output = await WriteAsync(source, rows, _options);

            // Assert
            HasColsElement(output).Should().BeFalse(because: "None writes no explicit column widths");
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Column(1).Width.Should().Be(sheet.ColumnWidth);
            sheet.Column(2).Width.Should().Be(sheet.ColumnWidth);
        }

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_NoneMode_IgnoresContentAndWidthsDictionary(RowSource source)
        {
            // Arrange
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Wide }];
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.None, ColumnWidths: new Dictionary<string, double> { ["ShortColumn"] = 33 })
            };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            HasColsElement(output).Should().BeFalse();
        }

        // ------------------------------------------------------------ Explicit

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_ExplicitMode_AppliesWidthsByColumnName(RowSource source)
        {
            // Arrange: the dictionary is keyed by name, so its order differs from the column order
            WidthRow[] rows = [new() { ShortColumn = Narrow, LongColumn = Narrow }];
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(
                    Mode: AutoFitMode.Explicit,
                    ColumnWidths: new Dictionary<string, double> { ["LongColumn"] = 42.5, ["ShortColumn"] = 15 })
            };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            XmlWidth(sheet.Column(1)).Should().BeApproximately(15, 0.01);
            XmlWidth(sheet.Column(2)).Should().BeApproximately(42.5, 0.01);
        }

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_ExplicitMode_DoesNotMeasureContent(RowSource source)
        {
            // Arrange: very wide content in a column that has an explicit width
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Wide }];
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Explicit, ColumnWidths: new Dictionary<string, double> { ["ShortColumn"] = 10 })
            };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            XmlWidth(package.Worksheet(1).Column(1)).Should().BeApproximately(10, 0.01, because: "the explicit width wins over the content");
        }

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_ExplicitModeMissingColumn_LeavesExcelDefault(RowSource source)
        {
            // Arrange
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Wide }];
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Explicit, ColumnWidths: new Dictionary<string, double> { ["ShortColumn"] = 10 })
            };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Column(2).Width.Should().Be(sheet.ColumnWidth, because: "LongColumn is not in the dictionary and Explicit does not measure");
        }

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_ExplicitModeWithoutDictionary_LeavesEveryColumnAtDefault(RowSource source)
        {
            // Arrange
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Wide }];
            ExcelWriterOptions options = _options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Explicit) };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            HasColsElement(output).Should().BeFalse();
        }

        [Theory]
        [MemberData(nameof(EverySource))]
        public async Task CreateExcelFileAsync_ExplicitWidthsOutsideMinMax_IsNotClamped(RowSource source)
        {
            // Arrange: the clamp belongs to the measured modes only
            WidthRow[] rows = [new() { ShortColumn = Narrow, LongColumn = Narrow }];
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(
                    Mode: AutoFitMode.Explicit,
                    MinWidth: 8,
                    MaxWidth: 60,
                    ColumnWidths: new Dictionary<string, double> { ["ShortColumn"] = 3, ["LongColumn"] = 90 })
            };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            XmlWidth(sheet.Column(1)).Should().BeApproximately(3, 0.01);
            XmlWidth(sheet.Column(2)).Should().BeApproximately(90, 0.01);
        }

        // ------------------------------------------------ Sample and Exact

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_MeasuredModes_WidensColumnToContent(RowSource source, AutoFitMode mode)
        {
            // Arrange
            WidthRow[] narrowRows = [new() { ShortColumn = Narrow, LongColumn = Narrow }];
            WidthRow[] wideRows = [new() { ShortColumn = Wide, LongColumn = Narrow }];

            // Act
            double narrow = await MeasureColumnWidthAsync(source, narrowRows, mode, column: 1);
            double wide = await MeasureColumnWidthAsync(source, wideRows, mode, column: 1);

            // Assert
            wide.Should().BeGreaterThan(narrow);
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_ExplicitWidthAndMeasuredMode_OverridesMeasuredForThatColumnOnly(RowSource source, AutoFitMode mode)
        {
            // Arrange
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Wide }];
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: mode, ColumnWidths: new Dictionary<string, double> { ["ShortColumn"] = 11 })
            };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            XmlWidth(sheet.Column(1)).Should().BeApproximately(11, 0.01);
            XmlWidth(sheet.Column(2)).Should().BeGreaterThan(20, because: "the other column is still measured");
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_NarrowColumn_RaisesToMinWidth(RowSource source, AutoFitMode mode)
        {
            // Arrange: header and value are both far narrower than MinWidth
            WidthRow[] rows = [new() { ShortColumn = Narrow, LongColumn = Narrow }];

            // Act
            double width = await MeasureColumnWidthAsync(source, rows, mode, column: 1, minWidth: 30);

            // Assert
            width.Should().BeApproximately(30, 0.01);
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_WideColumn_ClipsToMaxWidthWithoutInflatingShortOnes(RowSource source, AutoFitMode mode)
        {
            // Arrange: one short column, one whose value is far past MaxWidth
            WidthRow[] rows = [new() { ShortColumn = "A", LongColumn = new string('x', 500) }];
            ColumnWidthOptions widthOptions = new(Mode: mode, MinWidth: 8, MaxWidth: 60);

            // Act
            using MemoryStream output = await WriteAsync(source, rows, _options with { ColumnWidths = widthOptions });

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            double shortWidth = XmlWidth(sheet.Column(1));
            double longWidth = XmlWidth(sheet.Column(2));

            shortWidth.Should().BeInRange(widthOptions.MinWidth, widthOptions.MaxWidth);
            longWidth.Should().BeApproximately(widthOptions.MaxWidth, 0.01, because: "the 500-character value must clip to MaxWidth, not overflow it");
            shortWidth.Should().BeLessThan(longWidth);
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_MeasuredWidth_AddsPadding(RowSource source, AutoFitMode mode)
        {
            // Arrange
            WidthRow[] rows = [new() { ShortColumn = Wide, LongColumn = Narrow }];

            // Act
            double unpadded = await MeasureColumnWidthAsync(source, rows, mode, column: 1, padding: 0);
            double padded = await MeasureColumnWidthAsync(source, rows, mode, column: 1, padding: 5);

            // Assert
            (padded - unpadded).Should().BeApproximately(5, 0.01);
        }

        // ---------------------------------------------------------- Sample

        [Theory]
        [MemberData(nameof(SampleWindowMisses))]
        public async Task CreateExcelFileAsync_SampleMode_IgnoresWiderValueAfterSampledRows(RowSource source, int wideRowIndex)
        {
            // Arrange: only the first two data rows are sampled
            WidthRow[] withLateWideValue = FourRowsWithWideValueAt(wideRowIndex);
            WidthRow[] allNarrow = FourRowsWithWideValueAt(null);

            // Act
            double sampled = await MeasureColumnWidthAsync(source, withLateWideValue, AutoFitMode.Sample, column: 1, sampleRows: 2);
            double narrow = await MeasureColumnWidthAsync(source, allNarrow, AutoFitMode.Sample, column: 1, sampleRows: 2);

            // Assert
            sampled.Should().Be(narrow, because: $"row {wideRowIndex + 1} is past the 2 sampled rows");
        }

        [Theory]
        [MemberData(nameof(SampleWindowHits))]
        public async Task CreateExcelFileAsync_SampleMode_ReflectsWiderValueInsideSampledRows(RowSource source, int wideRowIndex)
        {
            // Arrange
            WidthRow[] withWideValue = FourRowsWithWideValueAt(wideRowIndex);
            WidthRow[] allNarrow = FourRowsWithWideValueAt(null);

            // Act
            double sampled = await MeasureColumnWidthAsync(source, withWideValue, AutoFitMode.Sample, column: 1, sampleRows: 2);
            double narrow = await MeasureColumnWidthAsync(source, allNarrow, AutoFitMode.Sample, column: 1, sampleRows: 2);

            // Assert
            sampled.Should().BeGreaterThan(narrow);
        }

        [Theory]
        [MemberData(nameof(SampleWindowMisses))]
        public async Task CreateExcelFileAsync_SampleMode_WritesEveryRowDespiteIgnoredLateValues(RowSource source, int wideRowIndex)
        {
            // Arrange
            WidthRow[] rows = FourRowsWithWideValueAt(wideRowIndex);
            ExcelWriterOptions options = _options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Sample, SampleRows: 2) };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.LastRowUsed()!.RowNumber().Should().Be(5);
            sheet.Cell(wideRowIndex + 2, 1).GetText().Should().Be(Wide);
        }

        [Theory]
        [InlineData(RowSource.Array, 3, 10)]
        [InlineData(RowSource.Array, 3, 3)]
        [InlineData(RowSource.DataTable, 3, 10)]
        [InlineData(RowSource.DataTable, 3, 3)]
        [InlineData(RowSource.Stream, 3, 10)]
        [InlineData(RowSource.Stream, 3, 3)]
        [InlineData(RowSource.UntypedStream, 3, 10)]
        [InlineData(RowSource.UntypedStream, 3, 3)]
        public async Task CreateExcelFileAsync_SheetShorterThanSampleRows_MatchesExactMode(RowSource source, int rowCount, int sampleRows)
        {
            // Arrange: the widest value is on the very last row
            WidthRow[] rows = [.. Enumerable.Range(0, rowCount).Select(i => new WidthRow { ShortColumn = i == rowCount - 1 ? Wide : Narrow, LongColumn = Narrow })];
            WidthRow[] narrowRows = [.. Enumerable.Range(0, rowCount).Select(_ => new WidthRow { ShortColumn = Narrow, LongColumn = Narrow })];

            // Act
            double sample = await MeasureColumnWidthAsync(source, rows, AutoFitMode.Sample, column: 1, sampleRows: sampleRows);
            double exact = await MeasureColumnWidthAsync(source, rows, AutoFitMode.Exact, column: 1);
            double narrow = await MeasureColumnWidthAsync(source, narrowRows, AutoFitMode.Exact, column: 1);

            // Assert
            sample.Should().Be(exact);
            exact.Should().BeGreaterThan(narrow, because: "the last row's wide value must be measured");
        }

        // ----------------------------------------------------------- Exact

        [Theory]
        [MemberData(nameof(EverySourceAndEveryWideRowIndex))]
        public async Task CreateExcelFileAsync_ExactMode_ReflectsWiderValueOnAnyRow(RowSource source, int wideRowIndex)
        {
            // Arrange
            WidthRow[] withWideValue = FourRowsWithWideValueAt(wideRowIndex);
            WidthRow[] allNarrow = FourRowsWithWideValueAt(null);

            // Act: SampleRows is deliberately small, to prove Exact does not look at it
            double exact = await MeasureColumnWidthAsync(source, withWideValue, AutoFitMode.Exact, column: 1, sampleRows: 2);
            double narrow = await MeasureColumnWidthAsync(source, allNarrow, AutoFitMode.Exact, column: 1, sampleRows: 2);

            // Assert
            exact.Should().BeGreaterThan(narrow);
        }

        [Theory]
        [MemberData(nameof(EverySourceAndEveryWideRowIndex))]
        public async Task CreateExcelFileAsync_ExactMode_WritesEveryRowAndKeepsWidths(RowSource source, int wideRowIndex)
        {
            // Arrange
            WidthRow[] rows = FourRowsWithWideValueAt(wideRowIndex);
            ExcelWriterOptions options = _options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) };

            // Act
            using MemoryStream output = await WriteAsync(source, rows, options);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.LastRowUsed()!.RowNumber().Should().Be(5);
            sheet.Cell(1, 1).GetFormattedString().Should().Be("ShortColumn");
            sheet.Cell(wideRowIndex + 2, 1).GetText().Should().Be(Wide);
            sheet.Column(1).Width.Should().BeGreaterThan(sheet.ColumnWidth);
        }

        // ------------------------------------------------ Header and style

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_AutoFilterButton_ReservesRoomForHeaderText(RowSource source, AutoFitMode mode)
        {
            // Arrange: the header caption is wider than the only value, so the auto-fitted width is
            // driven by the header - and Excel draws the filter drop-down inside that very header cell

            // Act
            double filtered = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: true);
            double unfiltered = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: false);

            // Assert
            filtered.Should().BeGreaterThan(unfiltered, because: "the drop-down button needs its own room next to the header text");
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_ValuesWiderThanHeaderAndButton_DoesNotInflate(RowSource source, AutoFitMode mode)
        {
            // Arrange / Act: the values dwarf the header, so the button allowance is already absorbed
            // by the value-driven width and must not widen the column any further
            double filtered = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: true, value: Wide);
            double unfiltered = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: false, value: Wide);

            // Assert
            filtered.Should().Be(unfiltered);
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_AutoFilterButton_KeepsAllowanceWithinMaxWidth(RowSource source, AutoFitMode mode)
        {
            // Arrange / Act: MaxWidth is tight enough that header text plus the button allowance would
            // overshoot it - the clamp still wins
            double filtered = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: true, maxWidth: 12);

            // Assert
            filtered.Should().BeApproximately(12, 0.01);
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_BoldRows_MeasuredWiderThanRegular(RowSource source, AutoFitMode mode)
        {
            // Arrange: the values drive the width, so only their weight can make the difference

            // Act
            double regular = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: false, value: Wide);
            double bold = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: false, value: Wide, rowStyle: _ => new ExcelStyle(Bold: true));

            // Assert
            bold.Should().BeGreaterThan(regular, because: "bold text is wider, so the RowStyle weight must be measured");
        }

        [Theory]
        [MemberData(nameof(EverySourceAndMeasuredMode))]
        public async Task CreateExcelFileAsync_BoldCells_MeasuredWiderThanRegular(RowSource source, AutoFitMode mode)
        {
            // Arrange: the values drive the width, and only the cell style (not RowStyle) carries the weight

            // Act
            double regular = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: false, value: Wide);
            double bold = await MeasureFirstColumnWidthAsync(source, mode, autoFilterHeader: false, value: Wide, cellStyle: (_, column, _) => column == 0 ? new ExcelStyle(Bold: true) : null);

            // Assert
            bold.Should().BeGreaterThan(regular, because: "bold text is wider, so the CellStyle weight must be measured");
        }

        // ------------------------------------------- What the measure sees

        // No clamping and no padding, so the column width is the raw measured width of the one cell
        static async Task<double> MeasureSingleCellAsync(object value, bool header = false, bool bold = false, Dictionary<Type, string>? numberFormatMap = null)
        {
            ExcelWriterOptions options = _options with
            {
                CreateHeaderRow = header,
                AutoFilterHeader = false,
                HeaderStyle = new ExcelStyle(Bold: bold),
                NumberFormatMap = numberFormatMap,
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact, MinWidth: 0, MaxWidth: 255, Padding: 0)
            };
            object?[][] rows = header ? [] : [[value]];
            using MemoryStream output = new();
            await new ExcelWriter(options).CreateExcelFileAsync("Report", [header ? (string)value : "A"], rows.ToAsyncEnumerable(), output);
            using XLWorkbook package = Reopen(output);
            return XmlWidth(package.Worksheet(1).Column(1));
        }

        [Fact]
        public async Task CreateExcelFileAsync_BoldHeader_MeasuredWiderThanRegular()
        {
            double bold = await MeasureSingleCellAsync("Customer return reason", header: true, bold: true);
            double regular = await MeasureSingleCellAsync("Customer return reason", header: true);

            bold.Should().BeGreaterThan(regular);
        }

        [Fact]
        public async Task CreateExcelFileAsync_DoubleValue_MeasuredAsGeneralFormatShowsIt()
        {
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            try
            {
                (await MeasureSingleCellAsync(0.1 + 0.2)).Should().Be(await MeasureSingleCellAsync("0.3"));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(true, "TRUE")]
        [InlineData(false, "FALSE")]
        public async Task CreateExcelFileAsync_BooleanValue_MeasuredAsExcelShowsIt(bool value, string displayed)
        {
            (await MeasureSingleCellAsync(value)).Should().Be(await MeasureSingleCellAsync(displayed));
        }

        public static TheoryData<object, string, string> ValuesWrittenAsText => new()
        {
            { new DateTimeOffset(2026, 1, 2, 3, 4, 5, 678, TimeSpan.FromHours(2)), "yyyy-MM-dd", "01/02/2026 03:04:05.678 +02:00" },
            { new TimeSpan(1, 2, 3, 4), "hh", "1.02:03:04" },
            { new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), "N", "0f8fad5b-d9cb-469f-a165-70867728950e" },
            { DayOfWeek.Wednesday, "D", "Wednesday" }
        };

        [Theory]
        [MemberData(nameof(ValuesWrittenAsText))]
        public async Task CreateExcelFileAsync_ValueWrittenAsText_MeasuredAsItsCellText(object value, string numberFormat, string cellText)
        {
            Dictionary<Type, string> numberFormatMap = new() { [value.GetType()] = numberFormat };
            double expected = await MeasureSingleCellAsync(cellText);

            (await MeasureSingleCellAsync(value)).Should().Be(expected);
            (await MeasureSingleCellAsync(value, numberFormatMap: numberFormatMap)).Should().Be(expected, because: "the number format has no effect on a text cell");
        }

        class NamedWidthRow
        {
            [ExcelField("Codice")]
            public string? Code { get; set; }
        }

        [Fact]
        public async Task CreateExcelFileAsync_ExplicitWidthOfDeclaredColumnName_IsApplied()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Explicit, ColumnWidths: new Dictionary<string, double> { ["Codice"] = 30 })
            };
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(options).CreateExcelFileAsync("Report", new NamedWidthRow[] { new() { Code = "R01" } }, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            XmlWidth(package.Worksheet(1).Column(1)).Should().BeApproximately(30, 0.01);
        }

        // ---------------------------------------------------------- Helpers

        // ClosedXML reports a column width minus the 0.7106 padding Excel adds in the file; the writer asserts on the file value.
        const double XmlWidthPadding = 0.710625;

        static double XmlWidth(IXLColumn column) => column.Width + XmlWidthPadding;

        static bool HasColsElement(MemoryStream written)
        {
            using ZipArchive archive = new(new MemoryStream(written.ToArray()), ZipArchiveMode.Read);
            using StreamReader reader = new(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            return reader.ReadToEnd().Contains("<cols>");
        }

        // Four data rows whose first column is narrow everywhere except, optionally, at the given 0-based row
        static WidthRow[] FourRowsWithWideValueAt(int? wideRowIndex) =>
            [.. Enumerable.Range(0, 4).Select(i => new WidthRow { ShortColumn = i == wideRowIndex ? Wide : Narrow, LongColumn = Narrow })];

        static async Task<double> MeasureColumnWidthAsync(
            RowSource source,
            WidthRow[] rows,
            AutoFitMode mode,
            int column,
            double minWidth = 8,
            double maxWidth = 60,
            double padding = 0.75,
            int sampleRows = 1_000)
        {
            ExcelWriterOptions options = _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: mode, MinWidth: minWidth, MaxWidth: maxWidth, Padding: padding, SampleRows: sampleRows)
            };

            using MemoryStream output = await WriteAsync(source, rows, options);
            using XLWorkbook package = Reopen(output);
            return XmlWidth(package.Worksheet(1).Column(column));
        }

        static async Task<double> MeasureFirstColumnWidthAsync(RowSource source, AutoFitMode mode, bool autoFilterHeader, string value = "a", double maxWidth = 60, Func<int, ExcelStyle?>? rowStyle = null, Func<int, int, object?[], ExcelStyle?>? cellStyle = null)
        {
            WidthRow[] rows = [new() { ShortColumn = value, LongColumn = Narrow }];
            ExcelWriterOptions options = _options with
            {
                AutoFilterHeader = autoFilterHeader,
                ColumnWidths = new ColumnWidthOptions(Mode: mode, MaxWidth: maxWidth),
                RowStyle = rowStyle,
                CellStyle = cellStyle
            };

            using MemoryStream output = await WriteAsync(source, rows, options);
            using XLWorkbook package = Reopen(output);
            return XmlWidth(package.Worksheet(1).Column(1));
        }

        static async Task<MemoryStream> WriteAsync(RowSource source, WidthRow[] rows, ExcelWriterOptions options)
        {
            ExcelWriter writer = new(options);
            MemoryStream output = new();

            switch (source)
            {
                case RowSource.Array:
                    await writer.CreateExcelFileAsync("Report", rows, output);
                    break;
                case RowSource.Stream:
                    await writer.CreateExcelFileAsync("Report", rows.ToAsyncEnumerable(), output);
                    break;
                case RowSource.DataTable:
                    await writer.CreateExcelFileAsync("Report", ToDataTable(rows), output);
                    break;
                case RowSource.UntypedStream:
                    await writer.CreateExcelFileAsync("Report", [nameof(WidthRow.ShortColumn), nameof(WidthRow.LongColumn)], ToUntypedRows(rows), output);
                    break;
            }

            return output;
        }

        static IAsyncEnumerable<object?[]> ToUntypedRows(WidthRow[] rows) =>
            rows.Select(row => new object?[] { row.ShortColumn, row.LongColumn }).ToAsyncEnumerable();

        static DataTable ToDataTable(WidthRow[] rows)
        {
            DataTable table = new("Report");
            table.Columns.Add(nameof(WidthRow.ShortColumn), typeof(string));
            table.Columns.Add(nameof(WidthRow.LongColumn), typeof(string));

            foreach (WidthRow row in rows)
            {
                table.Rows.Add(row.ShortColumn, row.LongColumn);
            }

            return table;
        }
    }

    /// <summary>The four kinds of row source, each with its own column-width code path.</summary>
    public enum RowSource { Array, DataTable, Stream, UntypedStream }
}
