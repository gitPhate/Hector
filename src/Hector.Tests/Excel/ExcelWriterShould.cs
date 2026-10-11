using System.Data;
using System.Drawing;
using FluentAssertions;
using OfficeOpenXml;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelWriterShould
    {
        static ExcelWriterShould()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        }

        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        static ReportRow[] SampleRows() =>
        [
            new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), Hours = 7.5m, Note = "Development" },
            new() { Member = "bruno.bianchi", Date = new DateTime(2026, 3, 16), Hours = 4m, Note = null }
        ];

        static ExcelPackage Reopen(MemoryStream written) => new(new MemoryStream(written.ToArray()));

        static string Argb(string hex) => ExcelColor.FromHex(hex).ToArgb().ToString("X8");

        [Fact]
        public async Task WriteAHeaderRowWithPropertyNamesFollowedByDataRows()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];

            string[] header = [.. Enumerable.Range(1, 4).Select(column => sheet.Cells[1, column].Text)];
            header.Should().Equal("Member", "Date", "Hours", "Note");

            sheet.Cells[2, 1].Value.Should().Be("anna.rossi");
            sheet.Cells[2, 2].GetValue<DateTime>().Should().Be(new DateTime(2026, 3, 15));
            sheet.Cells[2, 3].GetValue<decimal>().Should().Be(7.5m);
            sheet.Cells[3, 1].Value.Should().Be("bruno.bianchi");
            sheet.Dimension.End.Row.Should().Be(3, because: "a header row plus one row per item is expected");
        }

        [Fact]
        public async Task WriteOnlyAttributedPropertiesSortedByOrderUnderTheirColumnNames()
        {
            // Arrange: Internal has no attribute, Name has no order (so it sorts by its declaration index, 2), Id and Code are ordered 5 and 1
            AttributedWriteRow[] rows = [new() { Id = 7, Code = "R01", Name = "Anna", Internal = "hidden" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];

            string[] header = [.. Enumerable.Range(1, 3).Select(column => sheet.Cells[1, column].Text)];
            header.Should().Equal("Codice", "Name", "Id");
            sheet.Cells[2, 1].Value.Should().Be("R01");
            sheet.Cells[2, 2].Value.Should().Be("Anna");
            sheet.Cells[2, 3].GetValue<int>().Should().Be(7);
            sheet.Dimension.End.Column.Should().Be(3);
        }

        [Fact]
        public async Task ExcludeAttributedPropertiesByPropertyName()
        {
            // Arrange
            AttributedWriteRow[] rows = [new() { Id = 7, Code = "R01", Name = "Anna" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output, propertiesToExclude: [nameof(AttributedWriteRow.Code)]);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];

            string[] header = [.. Enumerable.Range(1, 2).Select(column => sheet.Cells[1, column].Text)];
            header.Should().Equal("Name", "Id");
        }

        [Fact]
        public async Task ThrowWhenTwoAttributedPropertiesDeclareTheSameOrder()
        {
            // Arrange
            DuplicateOrderWriteRow[] rows = [new() { First = 1, Second = "x" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            (await writing.Should().ThrowAsync<NotSupportedException>()).WithMessage("*'First'*'Second'*Order = 2*");
        }

#if NET6_0_OR_GREATER
        [Fact]
        public async Task WriteDateOnlyAsADateAndTimeOnlyAsATimeOfDay()
        {
            // Arrange
            DateAndTimeRow[] rows = [new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(12, 0, 0) }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];

            sheet.Cells[2, 1].GetValue<DateTime>().Should().Be(new DateTime(2026, 3, 15));
            sheet.Cells[2, 1].Style.Numberformat.Format.Should().Be("yyyy-MM-dd");
            sheet.Cells[2, 2].GetValue<double>().Should().BeApproximately(0.5, 1e-9, because: "Excel stores noon as half a day");
            sheet.Cells[2, 2].Style.Numberformat.Format.Should().Be("HH:mm:ss");
        }

        [Theory]
        [InlineData("dd/mm/yyyy", "h:mm AM/PM")]
        [InlineData("dd/MM/yyyy", "HH:mm")]
        public async Task FinishTheWriteWhenAnExcelNumberFormatIsNotAValidDotNetFormat(string dayFormat, string timeFormat)
        {
            // Arrange: "dd/mm/yyyy" is rejected by DateOnly.ToString and "h:mm AM/PM" by TimeOnly.ToString
            ExcelWriterOptions options = _options with
            {
                TypeFormatMap = new Dictionary<Type, string> { { typeof(DateOnly), dayFormat }, { typeof(TimeOnly), timeFormat } }
            };
            DateAndTimeRow[] rows = [new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(12, 0, 0) }];
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Cells[2, 1].Style.Numberformat.Format.Should().Be(dayFormat);
            sheet.Cells[2, 2].Style.Numberformat.Format.Should().Be(timeFormat);
        }
#endif

        [Fact]
        public async Task ApplyTheConfiguredNumberFormatToTypedCells()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                TypeFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" } }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Cells[2, 2].Style.Numberformat.Format.Should().Be("dd/MM/yyyy", because: "the custom format wins over the default one");
            sheet.Cells[2, 3].Style.Numberformat.Format.Should().Be("#,##0.00", because: "the default decimal format still applies");
        }

        [Fact]
        public async Task FormatObjectDeclaredDataTableColumnsByTheRuntimeTypeOfEachValue()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                TypeFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(decimal), "#,##0.00" } }
            };
            DataTable table = new();
            table.Columns.Add("Amount", typeof(object));
            table.Columns.Add("Day", typeof(object));
            table.Rows.Add(7.5m, new DateTime(2026, 3, 15));
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", table, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Cells[2, 1].Style.Numberformat.Format.Should().Be("#,##0.00", because: "the decimal value's runtime type maps to the decimal format");
            sheet.Cells[2, 2].Style.Numberformat.Format.Should().Be("dd/MM/yyyy", because: "the DateTime value's runtime type maps to the date format");
        }

        public class ObjectRow
        {
            public object? Amount { get; set; }
            public object? Day { get; set; }
        }

        [Fact]
        public async Task FormatObjectDeclaredPropertiesByTheRuntimeTypeOfEachValueAndTolerateNulls()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                TypeFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(decimal), "#,##0.00" } }
            };
            ObjectRow[] rows =
            [
                new() { Amount = 7.5m, Day = new DateTime(2026, 3, 15) },
                new() { Amount = null, Day = "n/a" }
            ];
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Cells[2, 1].Style.Numberformat.Format.Should().Be("#,##0.00", because: "the decimal value's runtime type maps to the decimal format");
            sheet.Cells[2, 2].Style.Numberformat.Format.Should().Be("dd/MM/yyyy", because: "the DateTime value's runtime type maps to the date format");
            sheet.Cells[3, 1].Value.Should().BeNull(because: "a null value has no runtime type and stays an empty cell");
            sheet.Cells[3, 2].Value.Should().Be("n/a");
        }

        [Fact]
        public async Task StartDataAtTheFirstRowWhenTheHeaderRowIsDisabled()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            ExcelWriter writer = new(_options with { CreateHeaderRow = false });
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Cells[1, 1].Value.Should().Be("anna.rossi", because: "there must be no empty row above the data");
            sheet.Dimension.End.Row.Should().Be(2);

            ReportRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<ReportRow>(new MemoryStream(output.ToArray()), new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });
            readBack.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
        }

        [Theory]
        [InlineData("https://www.remira.com/", true)]
        [InlineData("http://intranet.remira.local/page", true)]
        [InlineData("see ticket #1234", false)]
        [InlineData("ftp://server/file.txt", false)]
        public async Task TurnAbsoluteWebUrlsAndNothingElseIntoHyperlinks(string cellText, bool expectHyperlink)
        {
            // Arrange
            LinkRow[] rows = [new() { Link = cellText }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelRange cell = package.Workbook.Worksheets[0].Cells[2, 1];
            if (expectHyperlink)
            {
                cell.Formula.Should().Be($"HYPERLINK(\"{cellText}\",\"{cellText}\")", because: "the writer represents hyperlinks as a HYPERLINK() formula, not an EPPlus-style hyperlink relationship");
                cell.Text.Should().Be(cellText, because: "the link must stay readable as plain text");
            }
            else
            {
                cell.Formula.Should().BeEmpty();
                cell.Value.Should().Be(cellText);
            }
        }

        [Theory]
        [InlineData(255, true)]
        [InlineData(256, false)]
        public async Task WriteUrlsLongerThanTheHyperlinkLimitAsPlainTextInsteadOfFailing(int urlLength, bool expectHyperlink)
        {
            // Arrange
            string url = "https://www.remira.com/" + new string('a', urlLength - "https://www.remira.com/".Length);
            LinkRow[] rows = [new() { Link = url }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelRange cell = package.Workbook.Worksheets[0].Cells[2, 1];
            cell.Text.Should().Be(url);
            if (expectHyperlink)
            {
                cell.Formula.Should().NotBeEmpty();
            }
            else
            {
                cell.Formula.Should().BeEmpty();
            }
        }

        [Fact]
        public async Task LeaveCellsUnstyledInsteadOfFailingWhenRowStyleExceedsTheStyleLimit()
        {
            // Arrange: every row asks for a different background color, far more than the 256 styles a sheet supports
            const int rowCount = 300;
            ExcelWriterOptions options = _options with
            {
                RowStyle = row => new ExcelStyle(BackgroundColor: ExcelColor.FromHex($"#{row:X6}"))
            };
            LinkRow[] rows = Enumerable.Range(0, rowCount).Select(i => new LinkRow { Link = $"row {i}" }).ToArray();
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Dimension.End.Row.Should().Be(rowCount + 1, because: "the write must complete with every row");
            sheet.Cells[rowCount + 1, 1].Value.Should().Be($"row {rowCount - 1}");
            sheet.Cells[2, 1].Style.Fill.PatternType.Should().NotBe(OfficeOpenXml.Style.ExcelFillStyle.None, because: "styles registered before the cap stay applied");
            sheet.Cells[rowCount + 1, 1].Style.Fill.PatternType.Should().Be(OfficeOpenXml.Style.ExcelFillStyle.None, because: "styles past the cap are dropped");
        }

        [Fact]
        public async Task ApplyHeaderStyleAndRowStyleBandingWithTheHeaderOnRowOne()
        {
            // Arrange: HeaderStyle marks the header bold with its own fill/font color; RowStyle bands every
            // even data row (2, 4, ...) and leaves odd rows (3, 5, ...) untouched
            ExcelStyle headerStyle = new(BackgroundColor: ExcelColor.FromHex("#FFCC00"), FontColor: ExcelColor.FromHex("#000080"), Bold: true);
            ExcelStyle bandStyle = new(BackgroundColor: ExcelColor.FromHex("#E0E0E0"));
            ExcelWriterOptions options = _options with
            {
                HeaderStyle = headerStyle,
                RowStyle = row => row % 2 == 0 ? bandStyle : null
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];

            sheet.Cells[1, 1].Style.Font.Bold.Should().BeTrue(because: "the header row carries HeaderStyle.Bold");
            sheet.Cells[1, 1].Style.Fill.BackgroundColor.Rgb.Should().Be(Argb("#FFCC00"));
            sheet.Cells[1, 1].Style.Font.Color.Rgb.Should().Be(Argb("#000080"));

            sheet.Cells[2, 1].Style.Fill.BackgroundColor.Rgb.Should().Be(Argb("#E0E0E0"), because: "row 2 is even, so RowStyle bands it");
            sheet.Cells[3, 1].Style.Fill.BackgroundColor.Rgb.Should().NotBe(Argb("#E0E0E0"), because: "row 3 is odd, so RowStyle returns null for it");
        }

        [Theory]
        [InlineData(Hector.Excel.ExcelHorizontalAlignment.Left, OfficeOpenXml.Style.ExcelHorizontalAlignment.Left)]
        [InlineData(Hector.Excel.ExcelHorizontalAlignment.Center, OfficeOpenXml.Style.ExcelHorizontalAlignment.Center)]
        [InlineData(Hector.Excel.ExcelHorizontalAlignment.Right, OfficeOpenXml.Style.ExcelHorizontalAlignment.Right)]
        public async Task ApplyWrapTextAndHorizontalAlignmentFromTheRowStyle(
            Hector.Excel.ExcelHorizontalAlignment alignment,
            OfficeOpenXml.Style.ExcelHorizontalAlignment expected)
        {
            // Arrange: only row 2 carries the style, so row 3 proves the settings do not leak
            ExcelStyle style = new(WrapText: true, HorizontalAlignment: alignment);
            ExcelWriterOptions options = _options with { RowStyle = row => row == 2 ? style : null };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            sheet.Cells[2, 1].Style.WrapText.Should().BeTrue();
            sheet.Cells[2, 1].Style.HorizontalAlignment.Should().Be(expected);
            sheet.Cells[3, 1].Style.WrapText.Should().BeFalse();
            sheet.Cells[3, 1].Style.HorizontalAlignment.Should().Be(OfficeOpenXml.Style.ExcelHorizontalAlignment.General);
        }

        [Fact]
        public async Task MergeWrapTextAndAlignmentOfTheHeaderAndRowOneStyles()
        {
            // Arrange: the header wraps and centers; RowStyle(1) right-aligns, which wins, while wrapping is kept
            ExcelWriterOptions options = _options with
            {
                HeaderStyle = new ExcelStyle(WrapText: true, HorizontalAlignment: Hector.Excel.ExcelHorizontalAlignment.Center),
                RowStyle = row => row == 1 ? new ExcelStyle(HorizontalAlignment: Hector.Excel.ExcelHorizontalAlignment.Right) : null
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelRange header = package.Workbook.Worksheets[0].Cells[1, 1];
            header.Style.WrapText.Should().BeTrue();
            header.Style.HorizontalAlignment.Should().Be(OfficeOpenXml.Style.ExcelHorizontalAlignment.Right);
        }

        [Theory]
        [InlineData(typeof(byte))]
        [InlineData(typeof(sbyte))]
        [InlineData(typeof(short))]
        [InlineData(typeof(ushort))]
        [InlineData(typeof(int))]
        [InlineData(typeof(uint))]
        [InlineData(typeof(long))]
        [InlineData(typeof(ulong))]
        public async Task ApplyTheIntegerGroupingFormatToEveryIntegralTypeWhenFormatIntegerValuesIsEnabled(Type integerType)
        {
            // Arrange
            ExcelWriterOptions options = _options with { FormatIntegerValues = true };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            DataTable table = new();
            table.Columns.Add("Value", integerType);
            table.Rows.Add(Convert.ChangeType(1, integerType));

            // Act
            await writer.CreateExcelFileAsync("Report", table, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            package.Workbook.Worksheets[0].Cells[2, 1].Style.Numberformat.Format.Should().Be("#,##0");
        }

        [Fact]
        public async Task LetAnExplicitTypeFormatOverrideTheIntegerGroupingFlag()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                FormatIntegerValues = true,
                TypeFormatMap = new Dictionary<Type, string> { [typeof(int)] = "0000" }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            CountRow[] rows = [new() { Count = 1234567 }];

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            package.Workbook.Worksheets[0].Cells[2, 1].Style.Numberformat.Format.Should().Be("0000");
        }

        [Fact]
        public async Task MergeARowStyleAndACustomNumberFormatIntoTheSameCellStyle()
        {
            // Arrange: row 2 is banded by RowStyle *and* its Hours column carries a custom TypeFormatMap format -
            // both effects must land on the same written cell, proving the two inputs merge into one cell style
            ExcelStyle bandStyle = new(BackgroundColor: ExcelColor.FromHex("#CCFFCC"));
            ExcelWriterOptions options = _options with
            {
                RowStyle = row => row == 2 ? bandStyle : null,
                TypeFormatMap = new Dictionary<Type, string> { { typeof(decimal), "0.0000" } }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelRange cell = package.Workbook.Worksheets[0].Cells[2, 3];
            cell.Style.Numberformat.Format.Should().Be("0.0000");
            cell.Style.Fill.BackgroundColor.Rgb.Should().Be(Argb("#CCFFCC"));
        }

        [Fact]
        public async Task KeepColumnWidthsWithinConfiguredBoundsWhenAutoFitting()
        {
            // Arrange: one short column, one column whose longest value is far past MaxWidth
            ColumnWidthOptions widthOptions = new(MinWidth: 8, MaxWidth: 60);
            ExcelWriterOptions options = _options with { ColumnWidths = widthOptions };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            WidthRow[] rows = [new() { ShortColumn = "A", LongColumn = new string('x', 500) }];

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelWorksheet sheet = package.Workbook.Worksheets[0];
            double shortWidth = sheet.Column(1).Width;
            double longWidth = sheet.Column(2).Width;

            shortWidth.Should().BeInRange(widthOptions.MinWidth, widthOptions.MaxWidth);
            longWidth.Should().Be(widthOptions.MaxWidth, because: "the 500-character value must clip to MaxWidth, not overflow it");
            shortWidth.Should().BeLessThan(longWidth, because: "the short column's own content must not be inflated up to MaxWidth too");
        }

        [Theory]
        [InlineData(WritePath.Collection)]
        [InlineData(WritePath.AsyncStream)]
        [InlineData(WritePath.AsyncStreamExact)]
        [InlineData(WritePath.DataTable)]
        public async Task ReserveRoomForTheAutoFilterButtonSoItDoesNotCoverTheHeaderText(WritePath path)
        {
            // Arrange: the header caption is far wider than the only value, so the auto-fitted width is
            // driven by the header - and Excel draws the filter drop-down inside that very header cell

            // Act
            double filtered = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: true);
            double unfiltered = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: false);

            // Assert
            filtered.Should().BeGreaterThan(unfiltered, because: "the drop-down button needs its own room next to the header text");
        }

        [Theory]
        [InlineData(WritePath.Collection)]
        [InlineData(WritePath.AsyncStream)]
        [InlineData(WritePath.AsyncStreamExact)]
        [InlineData(WritePath.DataTable)]
        public async Task NotInflateAColumnWhoseValuesAlreadyOutgrowTheHeaderAndItsFilterButton(WritePath path)
        {
            // Arrange / Act: same column, but now the values dwarf the header, so the button allowance is
            // already absorbed by the value-driven width and must not widen the column any further
            double filtered = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: true, value: new string('x', 40));
            double unfiltered = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: false, value: new string('x', 40));

            // Assert
            filtered.Should().Be(unfiltered);
        }

        [Theory]
        [InlineData(WritePath.Collection)]
        [InlineData(WritePath.AsyncStream)]
        [InlineData(WritePath.AsyncStreamExact)]
        [InlineData(WritePath.DataTable)]
        public async Task KeepTheAutoFilterButtonAllowanceWithinMaxWidth(WritePath path)
        {
            // Arrange / Act: MaxWidth is tight enough that header text plus the button allowance would
            // overshoot it - the clamp still wins
            double filtered = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: true, maxWidth: 12);

            // Assert
            filtered.Should().Be(12);
        }

        [Theory]
        [InlineData(WritePath.Collection)]
        [InlineData(WritePath.AsyncStream)]
        [InlineData(WritePath.AsyncStreamExact)]
        [InlineData(WritePath.DataTable)]
        public async Task MeasureBoldRowsWiderThanRegularOnes(WritePath path)
        {
            // Arrange: the values drive the width, so only their weight can make the difference
            string value = new('x', 40);

            // Act
            double regular = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: false, value: value);
            double bold = await MeasureFirstColumnWidthAsync(path, autoFilterHeader: false, value: value, rowStyle: _ => new ExcelStyle(Bold: true));

            // Assert
            bold.Should().BeGreaterThan(regular, because: "bold text is wider, so the RowStyle weight must be measured");
        }

        static async Task<double> MeasureFirstColumnWidthAsync(WritePath path, bool autoFilterHeader, string value = "a", double maxWidth = 60, Func<int, ExcelStyle?>? rowStyle = null)
        {
            AutoFilterWidthRow[] rows = [new() { LongHeaderNameForFiltering = value }];
            AutoFitMode mode = path == WritePath.AsyncStreamExact ? AutoFitMode.Exact : AutoFitMode.Auto;
            ExcelWriterOptions options = _options with
            {
                AutoFilterHeader = autoFilterHeader,
                ColumnWidths = new ColumnWidthOptions(Mode: mode, MaxWidth: maxWidth),
                RowStyle = rowStyle
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            switch (path)
            {
                case WritePath.Collection:
                    await writer.CreateExcelFileAsync("Report", rows, output);
                    break;
                case WritePath.AsyncStream:
                case WritePath.AsyncStreamExact:
                    await writer.CreateExcelFileAsync("Report", rows.ToAsyncEnumerable(), output);
                    break;
                case WritePath.DataTable:
                    await writer.CreateExcelFileAsync("Report", ToDataTable(rows), output);
                    break;
            }

            using ExcelPackage package = Reopen(output);
            return package.Workbook.Worksheets[0].Column(1).Width;
        }

        static DataTable ToDataTable(AutoFilterWidthRow[] rows)
        {
            DataTable table = new("Report");
            table.Columns.Add(nameof(AutoFilterWidthRow.LongHeaderNameForFiltering), typeof(string));

            foreach (AutoFilterWidthRow row in rows)
            {
                table.Rows.Add(row.LongHeaderNameForFiltering);
            }

            return table;
        }

        [Fact]
        public async Task LeaveUrlShapedTextAsPlainTextWhenHyperlinkDetectionIsDisabled()
        {
            // Arrange
            ExcelWriterOptions options = _options with { DetectHyperlinks = false };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            LinkRow[] rows = [new() { Link = "https://www.remira.com/" }];

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using ExcelPackage package = Reopen(output);
            ExcelRange cell = package.Workbook.Worksheets[0].Cells[2, 1];
            cell.Formula.Should().BeEmpty();
            cell.Value.Should().Be("https://www.remira.com/");
        }

        [Fact]
        public async Task RoundTripDataThroughTheStreamingApiAndTheReader()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows.ToAsyncEnumerable(), output);
            ReportRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<ReportRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
        }

        [Fact]
        public async Task WriteTheAuthorTitleAndSubjectAsDocumentProperties()
        {
            // Arrange
            ExcelWriterOptions options = _options with { Subject = "Monthly hours" };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using ExcelPackage package = Reopen(output);
            package.Workbook.Properties.Author.Should().Be(options.Author);
            package.Workbook.Properties.Title.Should().Be(options.Title);
            package.Workbook.Properties.Subject.Should().Be("Monthly hours");
        }

        [Fact(Skip = "Skipped because it produces a real excel file to look at")]
        public async Task GenerateTheGoldenSampleWorkbookForManualInspection()
        {
            // THROWAWAY - point 14 golden-sample generator, not meant to stay in the suite. Run once, open the
            // output in Excel/LibreOffice, then this method is deleted.
            ExcelWriterOptions options = CreateOptions("Golden sample", createHeaderRow: true);
            ExcelWriter writer = new(options);
            GoldenSampleRow[] rows =
            [
                new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), ShippedDate = new DateTime(2026, 3, 18), Amount = 1234.5m, Quantity = 3, Approved = true, Link = "https://www.remira.com/", Note = "Development" },
                new() { Member = "bruno.bianchi", Date = new DateTime(2026, 3, 16), ShippedDate = null, Amount = 987.25m, Quantity = 1, Approved = false, Link = "https://www.remira.com/support", Note = null },
                new() { Member = "carla.verdi", Date = new DateTime(2026, 3, 17), ShippedDate = new DateTime(2026, 3, 20), Amount = 42.0m, Quantity = 10, Approved = true, Link = "not a link", Note = "Rush order" }
            ];

            string outputPath = "sisifo-golden-sample.xlsx";
            using FileStream output = new(outputPath, FileMode.Create, FileAccess.Write);
            await writer.CreateExcelFileAsync("Sample", rows, output);

            File.Exists(outputPath).Should().BeTrue();
        }

        static ExcelWriterOptions CreateOptions(string title, bool createHeaderRow) =>
            _options with
            {
                Title = title,
                CreateHeaderRow = createHeaderRow,
                Subject = "Golden sample for manual verification",
                TypeFormatMap = new Dictionary<Type, string>
                {
                    { typeof(DateTime), "dd/MM/yyyy" },
                    { typeof(DateTime?), "dd/MM/yyyy" }
                },
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact),
                HeaderStyle = new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#4F81BD"), FontColor: Color.White, Bold: true),
                RowStyle = row => row % 2 == 0 ? new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#DCE6F1")) : null
            };
    }

    /// <summary>The four public write entry points, each with its own column-width code path.</summary>
    public enum WritePath { Collection, AsyncStream, AsyncStreamExact, DataTable }

#nullable disable

    public class ReportRow
    {
        public string Member { get; set; }
        public DateTime Date { get; set; }
        public decimal Hours { get; set; }
        public string Note { get; set; }
    }

    public class AttributedWriteRow
    {
        [ExcelField(5)]
        public int Id { get; set; }

        [ExcelField("Codice", Order = 1)]
        public string Code { get; set; }

        [ExcelField("Name")]
        public string Name { get; set; }

        public string Internal { get; set; }
    }

    public class DuplicateOrderWriteRow
    {
        [ExcelField(2)]
        public int First { get; set; }

        [ExcelField(2)]
        public string Second { get; set; }
    }

    public class LinkRow
    {
        public string Link { get; set; }
    }

    public class CountRow
    {
        public int Count { get; set; }
    }

    public class WidthRow
    {
        public string ShortColumn { get; set; }
        public string LongColumn { get; set; }
    }

    public class AutoFilterWidthRow
    {
        public string LongHeaderNameForFiltering { get; set; }
    }

    public class GoldenSampleRow
    {
        public string Member { get; set; }
        public DateTime Date { get; set; }
        public DateTime? ShippedDate { get; set; }
        public decimal Amount { get; set; }
        public int Quantity { get; set; }
        public bool Approved { get; set; }
        public string Link { get; set; }
        public string Note { get; set; }
    }
}
