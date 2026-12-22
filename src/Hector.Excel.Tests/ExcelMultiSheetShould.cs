using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests
{
    public class ExcelMultiSheetShould
    {
        const string Narrow = "a";
        static readonly string Wide = new('w', 40);

        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        // ClosedXML reports a column width minus the 0.7106 padding Excel adds in the file.
        const double XmlWidthPadding = 0.710625;

        static XLWorkbook Reopen(MemoryStream written) => new(new MemoryStream(written.ToArray()));

        static double XmlWidth(IXLWorksheet sheet, int column) => sheet.Column(column).Width + XmlWidthPadding;

        static ReportRow[] ReportRows() =>
        [
            new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), Hours = 7.5m, Note = "Development" },
            new() { Member = "bruno.bianchi", Date = new DateTime(2026, 3, 16), Hours = 4m, Note = null }
        ];

        static WidthRow[] WidthRows(string shortValue, string longValue) =>
            [new() { ShortColumn = shortValue, LongColumn = longValue }];

        static async IAsyncEnumerable<WidthRow> Stream(string shortValue, string longValue)
        {
            await Task.Yield();
            yield return new WidthRow { ShortColumn = shortValue, LongColumn = longValue };
        }

        static readonly string[] WidthColumns = [nameof(WidthRow.ShortColumn), nameof(WidthRow.LongColumn)];

        static async IAsyncEnumerable<object?[]> UntypedStream(string shortValue, string longValue)
        {
            await Task.Yield();
            yield return [shortValue, longValue];
        }

        // A streamed sheet over WidthRow's two columns, typed or untyped
        static ExcelSheet StreamedSheet(string name, string shortValue, string longValue, bool untyped) =>
            untyped
                ? new ExcelAsyncSheet(name, WidthColumns, UntypedStream(shortValue, longValue))
                : new ExcelAsyncSheet<WidthRow>(name, Stream(shortValue, longValue));

        static async IAsyncEnumerable<object?[]> TeamTotals()
        {
            await Task.Yield();
            yield return ["gamma", 7];
        }

        static DataTable Table()
        {
            DataTable table = new("Totals");
            table.Columns.Add("Team", typeof(string));
            table.Columns.Add("Total", typeof(int));
            table.Rows.Add("alpha", 12);
            table.Rows.Add("beta", 30);
            return table;
        }

        [Fact]
        public async Task CreateExcelFileAsync_Sheets_WritesOneWorksheetPerSheetInGivenOrder()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("Hours", ReportRows()),
                new ExcelAsyncSheet<WidthRow>("Streamed", Stream("s", "l")),
                new ExcelDataTableSheet("Totals", Table()),
                new ExcelAsyncSheet("Untyped", ["Team", "Total"], TeamTotals())
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheets.Select(w => w.Name).Should().Equal("Hours", "Streamed", "Totals", "Untyped");

            IXLWorksheet hours = package.Worksheet("Hours");
            hours.Cell(1, 1).GetText().Should().Be("Member");
            hours.Cell(3, 1).GetText().Should().Be("bruno.bianchi");

            IXLWorksheet streamed = package.Worksheet("Streamed");
            streamed.Cell(1, 2).GetText().Should().Be("LongColumn");
            streamed.Cell(2, 1).GetText().Should().Be("s");

            IXLWorksheet totals = package.Worksheet("Totals");
            totals.Cell(1, 2).GetText().Should().Be("Total");
            totals.Cell(3, 2).GetValue<int>().Should().Be(30);

            IXLWorksheet untyped = package.Worksheet("Untyped");
            untyped.Cell(1, 2).GetText().Should().Be("Total");
            untyped.Cell(2, 1).GetText().Should().Be("gamma");
            untyped.Cell(2, 2).GetValue<int>().Should().Be(7);
        }

        [Fact]
        public async Task CreateExcelFileAsync_Sheets_AppliesExclusionsToThatSheetOnly()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("First", ReportRows(), ["Note"]),
                new ExcelArraySheet<ReportRow>("Second", ReportRows(), ["hours"]),
                new ExcelDataTableSheet("Third", Table(), ["TEAM"])
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            Headers(package.Worksheet("First")).Should().Equal("Member", "Date", "Hours");
            Headers(package.Worksheet("Second")).Should().Equal("Member", "Date", "Note");
            Headers(package.Worksheet("Third")).Should().Equal("Total");
        }

        [Fact]
        public async Task CreateExcelFileAsync_Sheets_AppliesSameStyleToEverySheet()
        {
            // Arrange
            ExcelWriter writer = new(_options with { HeaderStyle = new ExcelStyle(Bold: true) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("First", ReportRows()),
                new ExcelDataTableSheet("Second", Table()),
                new ExcelAsyncSheet("Third", WidthColumns, UntypedStream("s", "l"))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            foreach (IXLWorksheet sheet in package.Worksheets)
            {
                sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue(because: $"the header style applies to '{sheet.Name}'");
                sheet.Cell(2, 1).Style.Font.Bold.Should().BeFalse();
                sheet.AutoFilter.IsEnabled.Should().BeTrue(because: $"'{sheet.Name}' has a header row");
            }
        }

        [Fact]
        public async Task CreateExcelFileAsync_SameTypeTwice_KeepsRowsApart()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("One", WidthRows("first", "x")),
                new ExcelArraySheet<WidthRow>("Two", [new() { ShortColumn = "second", LongColumn = "y" }, new() { ShortColumn = "third", LongColumn = "z" }])
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet("One").LastRowUsed()!.RowNumber().Should().Be(2);
            package.Worksheet("Two").LastRowUsed()!.RowNumber().Should().Be(3);
            package.Worksheet("Two").Cell(3, 1).GetText().Should().Be("third");
        }

        // Only async sheets, typed or untyped, are streamed: an array or a DataTable can be read twice, so those are measured upfront
        // and never go through the sample buffer or the temp file.
        [Theory]
        [InlineData(AutoFitMode.Sample, false)]
        [InlineData(AutoFitMode.Sample, true)]
        [InlineData(AutoFitMode.Exact, false)]
        [InlineData(AutoFitMode.Exact, true)]
        public async Task CreateExcelFileAsync_StreamedSheets_SizesEachFromItsOwnRows(AutoFitMode mode, bool untyped)
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                StreamedSheet("WideFirst", Wide, Narrow, untyped),
                StreamedSheet("WideSecond", Narrow, Wide, untyped)
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet first = package.Worksheet("WideFirst");
            IXLWorksheet second = package.Worksheet("WideSecond");
            XmlWidth(first, 1).Should().BeGreaterThanOrEqualTo(40);
            XmlWidth(first, 2).Should().BeLessThan(20);
            XmlWidth(second, 1).Should().BeLessThan(20);
            XmlWidth(second, 2).Should().BeGreaterThanOrEqualTo(40);
        }

        [Fact]
        public async Task CreateExcelFileAsync_MaterialisedSheetsExactMode_SizesEachFromItsOwnRows()
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("WideFirst", WidthRows(Wide, Narrow)),
                new ExcelArraySheet<WidthRow>("WideSecond", WidthRows(Narrow, Wide))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            XmlWidth(package.Worksheet("WideFirst"), 1).Should().BeGreaterThanOrEqualTo(40);
            XmlWidth(package.Worksheet("WideFirst"), 2).Should().BeLessThan(20);
            XmlWidth(package.Worksheet("WideSecond"), 1).Should().BeLessThan(20);
            XmlWidth(package.Worksheet("WideSecond"), 2).Should().BeGreaterThanOrEqualTo(40);
        }

        [Fact]
        public async Task CreateExcelFileAsync_AutoFitOff_LeavesEverySheetAtDefaultWidth()
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.None) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("One", WidthRows(Wide, Wide)),
                new ExcelAsyncSheet<WidthRow>("Two", Stream(Wide, Wide)),
                new ExcelAsyncSheet("Three", WidthColumns, UntypedStream(Wide, Wide))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            foreach (IXLWorksheet sheet in package.Worksheets)
            {
                sheet.Column(1).Width.Should().Be(sheet.ColumnWidth, because: $"'{sheet.Name}' is not auto-fitted");
                sheet.Column(2).Width.Should().Be(sheet.ColumnWidth);
            }
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public async Task CreateExcelFileAsync_MixedSheetsExactMode_PatchesOnlyStreamedSheets(bool streamedFirst, bool untyped)
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) });
            using MemoryStream output = new();
            ExcelSheet streamed = StreamedSheet("Streamed", Wide, Narrow, untyped);
            ExcelSheet materialised = new ExcelArraySheet<WidthRow>("Materialised", WidthRows(Narrow, Wide));
            ExcelSheet[] sheets = streamedFirst ? [streamed, materialised] : [materialised, streamed];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet streamedSheet = package.Worksheet("Streamed");
            IXLWorksheet materialisedSheet = package.Worksheet("Materialised");
            XmlWidth(streamedSheet, 1).Should().BeGreaterThanOrEqualTo(40, because: "the streamed sheet is patched from its own temp pass");
            XmlWidth(streamedSheet, 2).Should().BeLessThan(20);
            XmlWidth(materialisedSheet, 1).Should().BeLessThan(20, because: "the materialised sheet keeps the widths it was written with");
            XmlWidth(materialisedSheet, 2).Should().BeGreaterThanOrEqualTo(40);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CreateExcelFileAsync_StreamedSheetNotFirstExactMode_KeepsHyperlinkFormulas(bool untyped)
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("Plain", WidthRows(Narrow, Narrow)),
                StreamedSheet("Links", "https://www.remira.com/", Narrow, untyped)
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell link = package.Worksheet("Links").Cell(2, 1);
            link.FormulaA1.Should().Be("HYPERLINK(\"https://www.remira.com/\",\"https://www.remira.com/\")");
        }

        [Fact]
        public async Task CreateExcelFileAsync_ExplicitWidths_AppliesToEverySheetHavingColumn()
        {
            // Arrange
            ExcelWriter writer = new(_options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Explicit, ColumnWidths: new Dictionary<string, double> { ["ShortColumn"] = 33 })
            });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("One", WidthRows(Narrow, Narrow)),
                new ExcelAsyncSheet<WidthRow>("Two", Stream(Narrow, Narrow)),
                new ExcelAsyncSheet("Three", WidthColumns, UntypedStream(Narrow, Narrow))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            XmlWidth(package.Worksheet("One"), 1).Should().BeApproximately(33, 1);
            XmlWidth(package.Worksheet("Two"), 1).Should().BeApproximately(33, 1);
            XmlWidth(package.Worksheet("Three"), 1).Should().BeApproximately(33, 1);
        }

        [Theory]
        [InlineData(SourceKind.Array)]
        [InlineData(SourceKind.Async)]
        [InlineData(SourceKind.DataTable)]
        [InlineData(SourceKind.UntypedAsync)]
        public async Task CreateExcelFileAsync_SingleSheetOverloads_WritesOneSheetWorkbook(SourceKind kind)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Task write = kind switch
            {
                SourceKind.Array => writer.CreateExcelFileAsync("Only", WidthRows("a", "b"), output, ["LongColumn"]),
                SourceKind.Async => writer.CreateExcelFileAsync("Only", Stream("a", "b"), output, ["LongColumn"]),
                SourceKind.DataTable => writer.CreateExcelFileAsync("Only", SingleRowTable(), output, ["LongColumn"]),
                // the caller shapes untyped rows, so it simply does not pass LongColumn
                SourceKind.UntypedAsync => writer.CreateExcelFileAsync("Only", ["ShortColumn"], SingleUntypedRow("a"), output),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            await write;

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheets.Should().ContainSingle().Which;
            sheet.Name.Should().Be("Only");
            Headers(sheet).Should().Equal("ShortColumn");
            sheet.Cell(2, 1).GetText().Should().Be("a");
        }

        public enum SourceKind { Array, Async, DataTable, UntypedAsync }

        static async IAsyncEnumerable<object?[]> SingleUntypedRow(string value)
        {
            await Task.Yield();
            yield return [value];
        }

        static DataTable SingleRowTable()
        {
            DataTable table = new("Only");
            table.Columns.Add("ShortColumn", typeof(string));
            table.Columns.Add("LongColumn", typeof(string));
            table.Rows.Add("a", "b");
            return table;
        }

        [Fact]
        public async Task CreateExcelFileAsync_NullSheet_ThrowsBeforeWriting()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets = [new ExcelArraySheet<ReportRow>("Fine", ReportRows()), null!];

            // Act
            Func<Task> write = () => writer.CreateExcelFileAsync(sheets, output);

            // Assert
            (await write.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("sheets");
            output.Length.Should().Be(0);
        }

        [Fact]
        public async Task CreateExcelFileAsync_EmptySheetList_Throws()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> write = () => writer.CreateExcelFileAsync([], output);

            // Assert
            (await write.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("sheets");
            output.Length.Should().Be(0);
        }

        [Theory]
        [InlineData("Orders", "Orders")]
        [InlineData("Orders", "orders")]
        [InlineData("ORDERS", "oRdErS")]
        public async Task CreateExcelFileAsync_SheetNamesDifferingByCase_ThrowsBeforeWriting(string first, string second)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>(first, ReportRows()),
                new ExcelArraySheet<ReportRow>(second, ReportRows())
            ];

            // Act
            Func<Task> write = () => writer.CreateExcelFileAsync(sheets, output);

            // Assert
            ArgumentException exception = (await write.Should().ThrowAsync<ArgumentException>().WithMessage("*more than once*")).Which;
            exception.ParamName.Should().Be("sheets");
            output.Length.Should().Be(0);
        }

        [Fact]
        public async Task CreateExcelFileAsync_InvalidLaterSheetName_ThrowsBeforeWriting()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("Fine", ReportRows()),
                new ExcelArraySheet<ReportRow>("Not/Fine", ReportRows())
            ];

            // Act
            Func<Task> write = () => writer.CreateExcelFileAsync(sheets, output);

            // Assert
            (await write.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("sheetName");
            output.Length.Should().Be(0);
        }

        static string[] Headers(IXLWorksheet sheet) =>
            [.. sheet.Row(1).CellsUsed().Select(c => c.GetText())];
    }
}
