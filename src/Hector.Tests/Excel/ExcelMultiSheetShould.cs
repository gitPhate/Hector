using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;
using System.Data;

namespace Hector.Tests.Excel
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
        public async Task WriteOneWorksheetPerSheetInTheGivenOrderWhateverTheSourceKind()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("Hours", ReportRows()),
                new ExcelAsyncSheet<WidthRow>("Streamed", Stream("s", "l")),
                new ExcelDataTableSheet("Totals", Table())
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheets.Select(w => w.Name).Should().Equal("Hours", "Streamed", "Totals");

            IXLWorksheet hours = package.Worksheet("Hours");
            hours.Cell(1, 1).GetText().Should().Be("Member");
            hours.Cell(3, 1).GetText().Should().Be("bruno.bianchi");

            IXLWorksheet streamed = package.Worksheet("Streamed");
            streamed.Cell(1, 2).GetText().Should().Be("LongColumn");
            streamed.Cell(2, 1).GetText().Should().Be("s");

            IXLWorksheet totals = package.Worksheet("Totals");
            totals.Cell(1, 2).GetText().Should().Be("Total");
            totals.Cell(3, 2).GetValue<int>().Should().Be(30);
        }

        [Fact]
        public async Task ApplyEachSheetsOwnExclusionsToThatSheetOnly()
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
        public async Task ApplyTheSameStyleOptionsToEverySheet()
        {
            // Arrange
            ExcelWriter writer = new(_options with { HeaderStyle = new ExcelStyle(Bold: true) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("First", ReportRows()),
                new ExcelDataTableSheet("Second", Table())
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
        public async Task KeepEachSheetsRowsApartWhenTheSameTypeIsWrittenTwice()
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

        // Only async sheets are streamed: an array or a DataTable can be read twice, so those are measured upfront
        // and never go through the sample buffer or the temp file.
        [Theory]
        [InlineData(AutoFitMode.Sample)]
        [InlineData(AutoFitMode.Exact)]
        public async Task SizeEachStreamedSheetFromItsOwnRows(AutoFitMode mode)
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelAsyncSheet<WidthRow>("WideFirst", Stream(Wide, Narrow)),
                new ExcelAsyncSheet<WidthRow>("WideSecond", Stream(Narrow, Wide))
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
        public async Task SizeEachMaterialisedSheetFromItsOwnRowsInExactMode()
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
        public async Task LeaveEverySheetAtTheDefaultWidthWhenAutoFitIsOff()
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.None) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("One", WidthRows(Wide, Wide)),
                new ExcelAsyncSheet<WidthRow>("Two", Stream(Wide, Wide))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            foreach (IXLWorksheet sheet in package.Worksheets)
            {
                XmlWidth(sheet, 1).Should().BeLessThan(20, because: $"'{sheet.Name}' is not auto-fitted");
                XmlWidth(sheet, 2).Should().BeLessThan(20);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task PatchOnlyTheStreamedSheetsWhenMixedWithMaterialisedOnesInExactMode(bool streamedFirst)
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) });
            using MemoryStream output = new();
            ExcelSheet streamed = new ExcelAsyncSheet<WidthRow>("Streamed", Stream(Wide, Narrow));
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

        [Fact]
        public async Task KeepTheHyperlinkFormulasOfAStreamedSheetThatIsNotTheFirstInExactMode()
        {
            // Arrange
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) });
            using MemoryStream output = new();
            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<WidthRow>("Plain", WidthRows(Narrow, Narrow)),
                new ExcelAsyncSheet<WidthRow>("Links", Stream("https://www.remira.com/", Narrow))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell link = package.Worksheet("Links").Cell(2, 1);
            link.FormulaA1.Should().Be("HYPERLINK(\"https://www.remira.com/\",\"https://www.remira.com/\")");
        }

        [Fact]
        public async Task ApplyTheExplicitWidthsToEverySheetHavingThatColumn()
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
                new ExcelAsyncSheet<WidthRow>("Two", Stream(Narrow, Narrow))
            ];

            // Act
            await writer.CreateExcelFileAsync(sheets, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            XmlWidth(package.Worksheet("One"), 1).Should().BeApproximately(33, 1);
            XmlWidth(package.Worksheet("Two"), 1).Should().BeApproximately(33, 1);
        }

        [Theory]
        [InlineData(SourceKind.Array)]
        [InlineData(SourceKind.Async)]
        [InlineData(SourceKind.DataTable)]
        public async Task WriteTheSingleSheetOverloadsAsOneSheetWorkbooks(SourceKind kind)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Task write = kind switch
            {
                SourceKind.Array => writer.CreateExcelFileAsync("Only", WidthRows("a", "b"), output, ["LongColumn"]),
                SourceKind.Async => writer.CreateExcelFileAsync("Only", Stream("a", "b"), output, ["LongColumn"]),
                _ => writer.CreateExcelFileAsync("Only", SingleRowTable(), output, ["LongColumn"])
            };
            await write;

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheets.Should().ContainSingle().Which;
            sheet.Name.Should().Be("Only");
            Headers(sheet).Should().Equal("ShortColumn");
            sheet.Cell(2, 1).GetText().Should().Be("a");
        }

        public enum SourceKind { Array, Async, DataTable }

        static DataTable SingleRowTable()
        {
            DataTable table = new("Only");
            table.Columns.Add("ShortColumn", typeof(string));
            table.Columns.Add("LongColumn", typeof(string));
            table.Rows.Add("a", "b");
            return table;
        }

        [Fact]
        public async Task RejectANullSheetBeforeWritingAnything()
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
        public async Task RejectAnEmptySheetList()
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
        public async Task RejectSheetNamesThatDifferAtMostByCaseBeforeWritingAnything(string first, string second)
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
            (await write.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Contain("more than once");
            output.Length.Should().Be(0);
        }

        [Fact]
        public async Task RejectAnInvalidNameOnALaterSheetBeforeWritingAnything()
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
