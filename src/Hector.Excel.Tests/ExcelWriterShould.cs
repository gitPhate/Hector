using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;
using static Hector.Excel.Tests.Fixtures.Workbooks;

namespace Hector.Excel.Tests
{
    public class ExcelWriterShould
    {
        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        static ReportRow[] SampleRows() =>
        [
            new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), Hours = 7.5m, Note = "Development" },
            new() { Member = "bruno.bianchi", Date = new DateTime(2026, 3, 16), Hours = 4m, Note = null }
        ];

        static async IAsyncEnumerable<object?[]> UntypedRows(params object?[][] rows)
        {
            foreach (object?[] row in rows)
            {
                await Task.Yield();
                yield return row;
            }
        }

        static int Argb(string hex) => ExcelColor.FromHex(hex).ToArgb();

        [Fact]
        public async Task CreateExcelFileAsync_TypedRows_WritesHeaderThenDataRows()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            string[] header = [.. Enumerable.Range(1, 4).Select(column => sheet.Cell(1, column).GetFormattedString())];
            header.Should().Equal("Member", "Date", "Hours", "Note");

            sheet.Cell(2, 1).GetText().Should().Be("anna.rossi");
            sheet.Cell(2, 2).GetValue<DateTime>().Should().Be(new DateTime(2026, 3, 15));
            sheet.Cell(2, 3).GetValue<decimal>().Should().Be(7.5m);
            sheet.Cell(3, 1).GetText().Should().Be("bruno.bianchi");
            sheet.LastRowUsed()!.RowNumber().Should().Be(3, because: "a header row plus one row per item is expected");
        }

        [Fact]
        public async Task CreateExcelFileAsync_AttributedProperties_WritesSortedByOrderUnderColumnNames()
        {
            // Arrange: Internal has no attribute, Name has no order (so it sorts by its declaration index, 2), Id and Code are ordered 5 and 1
            AttributedWriteRow[] rows = [new() { Id = 7, Code = "R01", Name = "Anna", Internal = "hidden" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            string[] header = [.. Enumerable.Range(1, 3).Select(column => sheet.Cell(1, column).GetFormattedString())];
            header.Should().Equal("Codice", "Name", "Id");
            sheet.Cell(2, 1).GetText().Should().Be("R01");
            sheet.Cell(2, 2).GetText().Should().Be("Anna");
            sheet.Cell(2, 3).GetValue<int>().Should().Be(7);
            sheet.LastColumnUsed()!.ColumnNumber().Should().Be(3);
        }

        [Fact]
        public async Task CreateExcelFileAsync_Exclusions_MatchByPropertyName()
        {
            // Arrange
            AttributedWriteRow[] rows = [new() { Id = 7, Code = "R01", Name = "Anna" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output, propertiesToExclude: [nameof(AttributedWriteRow.Code)]);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            string[] header = [.. Enumerable.Range(1, 2).Select(column => sheet.Cell(1, column).GetFormattedString())];
            header.Should().Equal("Name", "Id");
        }

        [Fact]
        public async Task CreateExcelFileAsync_PrivateGetter_ThrowsNamingThePropertyBeforeWriting()
        {
            // Arrange
            PrivateGetterRow[] rows = [new() { Visible = 1, Secret = 2 }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            await writing.Should().ThrowAsync<NotSupportedException>().WithMessage("*'Secret'*public getter*");
            output.Length.Should().Be(0);
        }

        [Fact]
        public async Task CreateExcelFileAsync_SetOnlyProperty_ThrowsNamingThePropertyBeforeWriting()
        {
            // Arrange
            SetOnlyRow[] rows = [new() { Visible = 1, Secret = 2 }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            await writing.Should().ThrowAsync<NotSupportedException>().WithMessage("*'Secret'*public getter*");
            output.Length.Should().Be(0);
        }

        [Fact]
        public async Task CreateExcelFileAsync_ExcludedPropertyWithoutPublicGetter_WritesTheOthers()
        {
            // Arrange
            SetOnlyRow[] rows = [new() { Visible = 1, Secret = 2 }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output, propertiesToExclude: [nameof(SetOnlyRow.Secret)]);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            sheet.Cell(1, 1).GetText().Should().Be("Visible");
            sheet.Cell(2, 1).GetValue<int>().Should().Be(1);
            sheet.LastColumnUsed()!.ColumnNumber().Should().Be(1);
        }

        [Fact]
        public async Task CreateExcelFileAsync_DuplicateOrder_Throws()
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

        [Fact]
        public async Task CreateExcelFileAsync_DateOnlyAndTimeOnly_WritesDateAndTimeOfDay()
        {
            // Arrange
            DateAndTimeRow[] rows = [new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(12, 0, 0) }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            sheet.Cell(2, 1).GetValue<DateTime>().Should().Be(new DateTime(2026, 3, 15));
            sheet.Cell(2, 1).Style.NumberFormat.Format.Should().Be("yyyy-MM-dd");
            sheet.Cell(2, 2).GetValue<double>().Should().BeApproximately(0.5, 1e-9, because: "Excel stores noon as half a day");
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be("HH:mm:ss");
        }

        [Theory]
        [InlineData("dd/mm/yyyy", "h:mm AM/PM")]
        [InlineData("dd/MM/yyyy", "HH:mm")]
        public async Task CreateExcelFileAsync_InvalidNumberFormat_FinishesWrite(string dayFormat, string timeFormat)
        {
            // Arrange: "dd/mm/yyyy" is rejected by DateOnly.ToString and "h:mm AM/PM" by TimeOnly.ToString
            ExcelWriterOptions options = _options with
            {
                NumberFormatMap = new Dictionary<Type, string> { { typeof(DateOnly), dayFormat }, { typeof(TimeOnly), timeFormat } }
            };
            DateAndTimeRow[] rows = [new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(12, 0, 0) }];
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).Style.NumberFormat.Format.Should().Be(dayFormat);
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be(timeFormat);
        }

        [Fact]
        public async Task CreateExcelFileAsync_ConfiguredNumberFormat_AppliesToTypedCells()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                NumberFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" } }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be("dd/MM/yyyy", because: "the custom format wins over the default one");
            sheet.Cell(2, 3).Style.NumberFormat.Format.Should().Be("#,##0.00", because: "the default decimal format still applies");
        }

        public class NullableRow
        {
            public DateTime? Day { get; set; }
            public decimal? Amount { get; set; }
        }

        [Fact]
        public async Task CreateExcelFileAsync_ValueTypeFormat_AppliesToNullableColumn()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                NumberFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(decimal), "0.0000" } }
            };
            NullableRow[] rows = [new() { Day = new DateTime(2026, 3, 15), Amount = 1.5m }];
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).Style.NumberFormat.Format.Should().Be("dd/MM/yyyy");
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be("0.0000");
        }

        [Fact]
        public async Task CreateExcelFileAsync_NullableDatesNoFormat_UsesDefaultFormat()
        {
            // Arrange
            NullableRow[] rows = [new() { Day = new DateTime(2026, 3, 15), Amount = 1.5m }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).Cell(2, 1).Style.NumberFormat.Format.Should().Be("yyyy-MM-dd");
        }

        [Fact]
        public async Task CreateExcelFileAsync_ObjectDataTableColumns_FormatsByRuntimeType()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                NumberFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(decimal), "#,##0.00" } }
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
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).Style.NumberFormat.Format.Should().Be("#,##0.00", because: "the decimal value's runtime type maps to the decimal format");
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be("dd/MM/yyyy", because: "the DateTime value's runtime type maps to the date format");
        }

        public class ObjectRow
        {
            public object? Amount { get; set; }
            public object? Day { get; set; }
        }

        [Fact]
        public async Task CreateExcelFileAsync_ObjectProperties_FormatsByRuntimeTypeAndTolerateNulls()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                NumberFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(decimal), "#,##0.00" } }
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
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).Style.NumberFormat.Format.Should().Be("#,##0.00", because: "the decimal value's runtime type maps to the decimal format");
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be("dd/MM/yyyy", because: "the DateTime value's runtime type maps to the date format");
            sheet.Cell(3, 1).IsEmpty().Should().BeTrue(because: "a null value has no runtime type and stays an empty cell");
            sheet.Cell(3, 2).GetText().Should().Be("n/a");
        }

        [Fact]
        public async Task CreateExcelFileAsync_UntypedRows_FormatsByRuntimeTypeAndWritesNullsAsEmpty()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                NumberFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(decimal), "#,##0.00" } }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            IAsyncEnumerable<object?[]> rows = UntypedRows(
                [7.5m, new DateTime(2026, 3, 15)],
                [null, "n/a"],
                [DBNull.Value, DBNull.Value]);

            // Act
            await writer.CreateExcelFileAsync("Report", ["Amount", "Day"], rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).Style.NumberFormat.Format.Should().Be("#,##0.00", because: "the decimal value's runtime type maps to the decimal format");
            sheet.Cell(2, 2).Style.NumberFormat.Format.Should().Be("dd/MM/yyyy", because: "the DateTime value's runtime type maps to the date format");
            sheet.Cell(3, 1).IsEmpty().Should().BeTrue(because: "a null value has no runtime type and stays an empty cell");
            sheet.Cell(3, 2).GetText().Should().Be("n/a");
            sheet.Cell(4, 1).IsEmpty().Should().BeTrue(because: "DBNull is written as an empty cell, as for a DataTable");
            sheet.Cell(4, 2).IsEmpty().Should().BeTrue();
        }

        [Fact]
        public async Task CreateExcelFileAsync_HeaderDisabled_StartsDataAtFirstRow()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            ExcelWriter writer = new(_options with { CreateHeaderRow = false });
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(1, 1).GetText().Should().Be("anna.rossi", because: "there must be no empty row above the data");
            sheet.LastRowUsed()!.RowNumber().Should().Be(2);

            ReportRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<ReportRow>(new MemoryStream(output.ToArray()), new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });
            readBack.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
        }

        [Theory]
        [InlineData("https://www.remira.com/", true)]
        [InlineData("http://intranet.remira.local/page", true)]
        [InlineData("see ticket #1234", false)]
        [InlineData("ftp://server/file.txt", false)]
        public async Task CreateExcelFileAsync_Urls_TurnsAbsoluteWebUrlsIntoHyperlinks(string cellText, bool expectHyperlink)
        {
            // Arrange
            LinkRow[] rows = [new() { Link = cellText }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            if (expectHyperlink)
            {
                cell.FormulaA1.Should().Be($"HYPERLINK(\"{cellText}\",\"{cellText}\")", because: "the writer represents hyperlinks as a HYPERLINK() formula, not a hyperlink relationship");
                cell.GetFormattedString().Should().Be(cellText, because: "the link must stay readable as plain text");
            }
            else
            {
                cell.FormulaA1.Should().BeEmpty();
                cell.GetText().Should().Be(cellText);
            }
        }

        [Theory]
        [InlineData(255, true)]
        [InlineData(256, false)]
        public async Task CreateExcelFileAsync_UrlOverHyperlinkLimit_WritesPlainText(int urlLength, bool expectHyperlink)
        {
            // Arrange
            string url = "https://www.remira.com/" + new string('a', urlLength - "https://www.remira.com/".Length);
            LinkRow[] rows = [new() { Link = url }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.GetFormattedString().Should().Be(url);
            if (expectHyperlink)
            {
                cell.FormulaA1.Should().NotBeEmpty();
            }
            else
            {
                cell.FormulaA1.Should().BeEmpty();
            }
        }

        [Theory]
        [InlineData("https://example.com/my file.pdf")]
        [InlineData("https://example.com/\"quoted\"")]
        [InlineData("https://example.com/a|b")]
        [InlineData("https://example.com/{a")]
        [InlineData("https://example.com/a}")]
        [InlineData("https://example.com/a\\b")]
        [InlineData("https://example.com/100%")]
        public async Task CreateExcelFileAsync_MalformedUrl_WritesPlainText(string url)
        {
            // Arrange
            LinkRow[] rows = [new() { Link = url }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.FormulaA1.Should().BeEmpty();
            cell.GetText().Should().Be(url);
        }

        // Each "à" takes one character in the cell and six once percent-encoded: these URLs are 255 and 256 characters long then.
        [Fact]
        public async Task CreateExcelFileAsync_UrlAtHyperlinkLimitOnceEncoded_WritesHyperlink()
        {
            // Arrange
            string url = "https://www.remira.com/" + new string('à', 38) + new string('a', 4);
            LinkRow[] rows = [new() { Link = url }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.GetFormattedString().Should().Be(url);
            cell.FormulaA1.Should().StartWith("HYPERLINK(\"https://www.remira.com/%C3%A0");
        }

        [Fact]
        public async Task CreateExcelFileAsync_UrlOverHyperlinkLimitOnceEncoded_WritesPlainText()
        {
            // Arrange
            string url = "https://www.remira.com/" + new string('à', 38) + new string('a', 5);
            LinkRow[] rows = [new() { Link = url }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.GetFormattedString().Should().Be(url);
            cell.FormulaA1.Should().BeEmpty();
        }

        const int MaxDistinctStyles = 4_000;

        [Fact]
        public async Task CreateExcelFileAsync_RowStyleOverStyleLimit_LeavesCellsUnstyled()
        {
            // Arrange: every row asks for a different background color, more than the workbook keeps
            const int rowCount = MaxDistinctStyles + 100;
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
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.LastRowUsed()!.RowNumber().Should().Be(rowCount + 1, because: "the write must complete with every row");
            sheet.Cell(rowCount + 1, 1).GetText().Should().Be($"row {rowCount - 1}");
            sheet.Cell(MaxDistinctStyles, 1).Style.Fill.PatternType.Should().NotBe(XLFillPatternValues.None, because: "styles registered before the cap stay applied");
            sheet.Cell(rowCount + 1, 1).Style.Fill.PatternType.Should().Be(XLFillPatternValues.None, because: "styles past the cap are dropped");
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellOverStyleLimit_KeepsNumberFormatAndLinkLook()
        {
            // Arrange
            const int rowCount = MaxDistinctStyles + 100;
            ExcelWriterOptions options = _options with
            {
                RowStyle = row => new ExcelStyle(BackgroundColor: ExcelColor.FromHex($"#{row:X6}"))
            };
            object?[][] rows = Enumerable.Range(0, rowCount).Select(i => new object?[] { "https://www.remira.com/", 1.5m }).ToArray();
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", ["Link", "Amount"], UntypedRows(rows), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            IXLCell link = sheet.Cell(rowCount + 1, 1);
            IXLCell amount = sheet.Cell(rowCount + 1, 2);
            link.Style.Fill.PatternType.Should().Be(XLFillPatternValues.None);
            link.Style.Font.Underline.Should().Be(XLFontUnderlineValues.Single);
            link.Style.Font.FontColor.Color.ToArgb().Should().Be(Color.Blue.ToArgb());
            amount.Style.Fill.PatternType.Should().Be(XLFillPatternValues.None);
            amount.Style.NumberFormat.Format.Should().Be("#,##0.00");
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellStyleOverStyleLimit_LeavesCellsUnstyled()
        {
            // Arrange: every row asks for a different background color, more than the workbook keeps
            const int rowCount = MaxDistinctStyles + 100;
            ExcelWriterOptions options = _options with
            {
                CellStyle = (row, column, values) => new ExcelStyle(BackgroundColor: ExcelColor.FromHex($"#{row:X6}"))
            };
            LinkRow[] rows = Enumerable.Range(0, rowCount).Select(i => new LinkRow { Link = $"row {i}" }).ToArray();
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.LastRowUsed()!.RowNumber().Should().Be(rowCount + 1, because: "the write must complete with every row");
            sheet.Cell(2, 1).Style.Fill.PatternType.Should().NotBe(XLFillPatternValues.None, because: "styles registered before the cap stay applied");
            sheet.Cell(rowCount + 1, 1).Style.Fill.PatternType.Should().Be(XLFillPatternValues.None, because: "styles past the cap are dropped");
        }

        [Fact]
        public async Task CreateExcelFileAsync_AlternatingRowStyles_KeepsStyleOnEveryCell()
        {
            // Arrange: three row styles cycle (two fills and no style), so each style's cached cell styles are revisited
            ExcelStyle styleA = new(BackgroundColor: ExcelColor.FromHex("#E0E0E0"));
            ExcelStyle styleB = new(BackgroundColor: ExcelColor.FromHex("#DCE6F1"));
            ExcelWriterOptions options = _options with
            {
                RowStyle = row => (row % 3) switch { 0 => styleA, 1 => styleB, _ => null }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            ReportRow[] rows = Enumerable.Range(0, 9).Select(i => new ReportRow { Member = $"member {i}", Date = new DateTime(2026, 3, 1), Hours = i, Note = $"note {i}" }).ToArray();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            for (int row = 2; row <= rows.Length + 1; ++row)
            {
                for (int column = 1; column <= 4; ++column)
                {
                    IXLFill fill = sheet.Cell(row, column).Style.Fill;

                    switch (row % 3)
                    {
                        case 0:
                            fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#E0E0E0"), because: $"row {row} uses style A");
                            break;
                        case 1:
                            fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#DCE6F1"), because: $"row {row} uses style B");
                            break;
                        default:
                            fill.PatternType.Should().Be(XLFillPatternValues.None, because: $"row {row} has no RowStyle");
                            break;
                    }
                }
            }
        }

        [Fact]
        public async Task CreateExcelFileAsync_HeaderAndRowBanding_AppliesWithHeaderOnRowOne()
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
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue(because: "the header row carries HeaderStyle.Bold");
            sheet.Cell(1, 1).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#FFCC00"));
            sheet.Cell(1, 1).Style.Font.FontColor.Color.ToArgb().Should().Be(Argb("#000080"));

            sheet.Cell(2, 1).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#E0E0E0"), because: "row 2 is even, so RowStyle bands it");
            sheet.Cell(3, 1).Style.Fill.PatternType.Should().Be(XLFillPatternValues.None, because: "row 3 is odd, so RowStyle returns null for it");
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellStyleSet_ColorsEachHeaderCellByColumn()
        {
            // Arrange: the header row is row 1 and its values are the column names, so the callback can pick a color by name
            List<object?[]> headerValuesSeen = [];
            ExcelWriterOptions options = _options with
            {
                CellStyle = (row, column, values) =>
                {
                    if (row != 1)
                    {
                        return null;
                    }

                    headerValuesSeen.Add([.. values]);
                    return new ExcelStyle(BackgroundColor: ExcelColor.FromHex(column == 0 ? "#2E8B57" : "#6495ED"));
                }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            sheet.Cell(1, 1).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#2E8B57"));
            sheet.Cell(1, 2).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#6495ED"));
            sheet.Cell(1, 4).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#6495ED"));
            sheet.Cell(2, 1).Style.Fill.PatternType.Should().Be(XLFillPatternValues.None, because: "the callback returns null for data rows");
            headerValuesSeen.Should().HaveCount(4).And.AllSatisfy(values => values.Should().Equal("Member", "Date", "Hours", "Note"));
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellStyleFromRowValues_ColorsCell()
        {
            // Arrange: Hours (column 2) is red only on the rows where it exceeds 5; the other cells of those rows stay plain
            ExcelStyle red = new(BackgroundColor: ExcelColor.FromHex("#FF0000"));
            ExcelWriterOptions options = _options with
            {
                CellStyle = (row, column, values) => row > 1 && column == 2 && (decimal)values[2]! > 5m ? red : null
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert: SampleRows() has 7.5 hours on row 2 and 4 on row 3
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            sheet.Cell(2, 3).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#FF0000"));
            sheet.Cell(2, 1).Style.Fill.PatternType.Should().Be(XLFillPatternValues.None, because: "only the Hours cell is styled");
            sheet.Cell(3, 3).Style.Fill.PatternType.Should().Be(XLFillPatternValues.None, because: "4 hours does not exceed the threshold");
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellStyleOverrides_ColorsButKeepsFlags()
        {
            // Arrange: CellStyle replaces the colors of the layers below it, while Bold/Italic are OR-ed with them
            ExcelWriterOptions options = _options with
            {
                HeaderStyle = new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#FFCC00"), Bold: true),
                RowStyle = row => row == 2 ? new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#E0E0E0"), Italic: true) : null,
                CellStyle = (row, column, values) => column == 0 ? new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#00AA00")) : null
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);

            sheet.Cell(1, 1).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#00AA00"), because: "CellStyle wins over HeaderStyle");
            sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue(because: "HeaderStyle's Bold survives");
            sheet.Cell(1, 2).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#FFCC00"), because: "CellStyle returns null for the other columns");
            sheet.Cell(2, 1).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#00AA00"), because: "CellStyle wins over RowStyle");
            sheet.Cell(2, 1).Style.Font.Italic.Should().BeTrue(because: "RowStyle's Italic survives");
            sheet.Cell(2, 2).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#E0E0E0"), because: "RowStyle still applies where CellStyle adds nothing");
        }

        [Theory]
        [InlineData(Hector.Excel.ExcelHorizontalAlignment.Left, XLAlignmentHorizontalValues.Left)]
        [InlineData(Hector.Excel.ExcelHorizontalAlignment.Center, XLAlignmentHorizontalValues.Center)]
        [InlineData(Hector.Excel.ExcelHorizontalAlignment.Right, XLAlignmentHorizontalValues.Right)]
        public async Task CreateExcelFileAsync_RowStyle_AppliesWrapTextAndAlignment(
            Hector.Excel.ExcelHorizontalAlignment alignment,
            XLAlignmentHorizontalValues expected)
        {
            // Arrange: only row 2 carries the style, so row 3 proves the settings do not leak
            ExcelStyle style = new(WrapText: true, HorizontalAlignment: alignment);
            ExcelWriterOptions options = _options with { RowStyle = row => row == 2 ? style : null };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).Style.Alignment.WrapText.Should().BeTrue();
            sheet.Cell(2, 1).Style.Alignment.Horizontal.Should().Be(expected);
            sheet.Cell(3, 1).Style.Alignment.WrapText.Should().BeFalse();
            sheet.Cell(3, 1).Style.Alignment.Horizontal.Should().Be(XLAlignmentHorizontalValues.General);
        }

        [Fact]
        public async Task CreateExcelFileAsync_HeaderAndRowOneStyles_MergesWrapTextAndAlignment()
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
            using XLWorkbook package = Reopen(output);
            IXLCell header = package.Worksheet(1).Cell(1, 1);
            header.Style.Alignment.WrapText.Should().BeTrue();
            header.Style.Alignment.Horizontal.Should().Be(XLAlignmentHorizontalValues.Right);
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
        public async Task CreateExcelFileAsync_FormatIntegerValues_WritesGroupedNumberForEveryIntegralType(Type integerType)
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
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.DataType.Should().Be(XLDataType.Number);
            cell.GetValue<int>().Should().Be(1);
            cell.Style.NumberFormat.Format.Should().Be("#,##0");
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
        public async Task CreateExcelFileAsync_IntegralType_WritesNumberWithoutGroupingByDefault(Type integerType)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            DataTable table = new();
            table.Columns.Add("Value", integerType);
            table.Rows.Add(Convert.ChangeType(1, integerType));

            // Act
            await writer.CreateExcelFileAsync("Report", table, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.DataType.Should().Be(XLDataType.Number);
            cell.GetValue<int>().Should().Be(1);
            cell.Style.NumberFormat.Format.Should().BeEmpty();
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public async Task CreateExcelFileAsync_NonFiniteDouble_WritesEmptyCell(double value)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", ["Value"], UntypedRows([value]), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).Cell(2, 1).IsEmpty().Should().BeTrue();
        }

        [Theory]
        [InlineData(float.NaN)]
        [InlineData(float.PositiveInfinity)]
        [InlineData(float.NegativeInfinity)]
        public async Task CreateExcelFileAsync_NonFiniteFloat_WritesEmptyCell(float value)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", ["Value"], UntypedRows([value]), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).Cell(2, 1).IsEmpty().Should().BeTrue();
        }

        [Fact]
        public async Task CreateExcelFileAsync_ExplicitTypeFormat_OverridesIntegerGroupingFlag()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                FormatIntegerValues = true,
                NumberFormatMap = new Dictionary<Type, string> { [typeof(int)] = "0000" }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            CountRow[] rows = [new() { Count = 1234567 }];

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).Cell(2, 1).Style.NumberFormat.Format.Should().Be("0000");
        }

        [Fact]
        public async Task CreateExcelFileAsync_RowStyleAndNumberFormat_MergesIntoSameCellStyle()
        {
            // Arrange: row 2 is banded by RowStyle *and* its Hours column carries a custom NumberFormatMap format -
            // both effects must land on the same written cell, proving the two inputs merge into one cell style
            ExcelStyle bandStyle = new(BackgroundColor: ExcelColor.FromHex("#CCFFCC"));
            ExcelWriterOptions options = _options with
            {
                RowStyle = row => row == 2 ? bandStyle : null,
                NumberFormatMap = new Dictionary<Type, string> { { typeof(decimal), "0.0000" } }
            };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 3);
            cell.Style.NumberFormat.Format.Should().Be("0.0000");
            cell.Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#CCFFCC"));
        }

        [Fact]
        public async Task CreateExcelFileAsync_HyperlinkDetectionDisabled_WritesPlainText()
        {
            // Arrange
            ExcelWriterOptions options = _options with { DetectHyperlinks = false };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();
            LinkRow[] rows = [new() { Link = "https://www.remira.com/" }];

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLCell cell = package.Worksheet(1).Cell(2, 1);
            cell.FormulaA1.Should().BeEmpty();
            cell.GetText().Should().Be("https://www.remira.com/");
        }

        [Fact]
        public async Task CreateExcelFileAsync_StreamingApi_RoundTripsThroughReader()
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
        public async Task CreateExcelFileAsync_UntypedStreamingApi_RoundTripsThroughReader()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            object?[][] untypedRows = [.. rows.Select(r => new object?[] { r.Member, r.Date, r.Hours, r.Note })];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", ["Member", "Date", "Hours", "Note"], UntypedRows(untypedRows), output);
            ReportRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<ReportRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
        }

        [Theory]
        [InlineData(AutoFitMode.None)]
        [InlineData(AutoFitMode.Sample)]
        [InlineData(AutoFitMode.Exact)]
        public async Task CreateExcelFileAsync_ReusedRowArray_WritesEveryRow(AutoFitMode mode)
        {
            // Arrange: Sample buffers rows and Exact writes a temp file first, so both would show a writer that kept the array instead of converting it
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });
            using MemoryStream output = new();

            async IAsyncEnumerable<object?[]> ReusedBuffer()
            {
                object?[] buffer = new object?[2];
                (string Text, int Number)[] values = [("a", 1), ("b", 2), ("c", 3)];

                foreach ((string text, int number) in values)
                {
                    await Task.Yield();
                    buffer[0] = text;
                    buffer[1] = number;
                    yield return buffer;
                }
            }

            // Act
            await writer.CreateExcelFileAsync("Report", ["Text", "Number"], ReusedBuffer(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).GetText().Should().Be("a");
            sheet.Cell(2, 2).GetValue<int>().Should().Be(1);
            sheet.Cell(3, 1).GetText().Should().Be("b");
            sheet.Cell(3, 2).GetValue<int>().Should().Be(2);
            sheet.Cell(4, 1).GetText().Should().Be("c");
            sheet.Cell(4, 2).GetValue<int>().Should().Be(3);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Bad/Name")]
        [InlineData("Bad[Name]")]
        [InlineData("Bad:Name")]
        [InlineData("Bad\\Name")]
        [InlineData("Bad?Name")]
        [InlineData("Bad*Name")]
        [InlineData("'Name")]
        [InlineData("Name'")]
        [InlineData("History")]
        [InlineData("history")]
        [InlineData("ThisSheetNameIsLongerThanThirtyOneCharacters")]
        public async Task CreateExcelFileAsync_SheetNameExcelRejects_Throws(string sheetName)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync(sheetName, SampleRows(), output);

            // Assert
            (await writing.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("sheetName");
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellOverExcelLimit_Throws()
        {
            // Arrange
            ReportRow[] rows = [new() { Member = new string('x', 32_768), Date = new DateTime(2026, 3, 15), Hours = 1m, Note = "after" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            (await writing.Should().ThrowAsync<InvalidOperationException>())
                .WithMessage("*'Member'*row 2*32768*");
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public async Task CreateExcelFileAsync_UntypedRowLengthMismatch_Throws(int length)
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();
            object?[] row = Enumerable.Repeat<object?>("x", length).ToArray();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", ["A", "B"], UntypedRows(row), output);

            // Assert
            await writing.Should().ThrowAsync<InvalidOperationException>().WithMessage($"*{length} values*2 columns*");
        }

        [Fact]
        public async Task CreateExcelFileAsync_CellAtExcelLimit_Writes()
        {
            // Arrange
            const int ExcelCellLimit = 32_767;
            ReportRow[] rows = [new() { Member = new string('x', ExcelCellLimit), Date = new DateTime(2026, 3, 15), Hours = 1m, Note = "after" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(2, 1).GetText().Length.Should().Be(ExcelCellLimit);
            sheet.Cell(2, 4).GetText().Should().Be("after");
        }

        [Fact]
        public async Task CreateExcelFileAsync_EmptySource_WritesOnlyHeader()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", Array.Empty<ReportRow>(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(1, 1).GetText().Should().Be("Member");
            sheet.LastRowUsed()!.RowNumber().Should().Be(1);
        }

        [Fact]
        public async Task CreateExcelFileAsync_EmptyUntypedSource_WritesOnlyGivenColumnNames()
        {
            // Arrange: the header does not come from a type for this source, so it must still be written when no row ever arrives
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", ["Member", "Hours"], UntypedRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(1, 1).GetText().Should().Be("Member");
            sheet.Cell(1, 2).GetText().Should().Be("Hours");
            sheet.LastRowUsed()!.RowNumber().Should().Be(1);
        }

        [Fact]
        public async Task CreateExcelFileAsync_EmptySourceNoHeader_WritesEmptyWorksheet()
        {
            // Arrange
            ExcelWriter writer = new(_options with { CreateHeaderRow = false });
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", Array.Empty<ReportRow>(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).IsEmpty().Should().BeTrue();
        }

        [Fact]
        public async Task CreateExcelFileAsync_HeaderRow_PutsAutoFilterUpToLastColumn()
        {
            // Arrange
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(_options).CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).AutoFilter.Range.RangeAddress.ToStringRelative().Should().Be("A1:D1");
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public async Task CreateExcelFileAsync_FilterOrHeaderDisabled_WritesNoAutoFilter(bool createHeaderRow, bool autoFilterHeader)
        {
            // Arrange
            ExcelWriter writer = new(_options with { CreateHeaderRow = createHeaderRow, AutoFilterHeader = autoFilterHeader });
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).AutoFilter.IsEnabled.Should().BeFalse();
        }

        [Fact]
        public async Task CreateExcelFileAsync_RowStyleWithoutHeader_NumbersFirstDataRowAsOne()
        {
            // Arrange
            ExcelWriterOptions options = _options with { CreateHeaderRow = false, RowStyle = row => row == 1 ? new ExcelStyle(Bold: true) : null };
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(options).CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue();
            sheet.Cell(2, 1).Style.Font.Bold.Should().BeFalse();
        }

        [Fact]
        public async Task CreateExcelFileAsync_RowStyle_AppliesFontSettings()
        {
            // Arrange
            ExcelStyle style = new(FontColor: ExcelColor.FromHex("#C00000"), Bold: true, Italic: true, Underline: true);
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(_options with { RowStyle = row => row == 2 ? style : null }).CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLFont font = package.Worksheet(1).Cell(2, 1).Style.Font;
            font.FontColor.Color.ToArgb().Should().Be(Argb("#C00000"));
            font.Bold.Should().BeTrue();
            font.Italic.Should().BeTrue();
            font.Underline.Should().Be(XLFontUnderlineValues.Single);
        }

        [Fact]
        public async Task CreateExcelFileAsync_LinkInStyledRow_KeepsFillAndBoldWithBlueUnderlinedText()
        {
            // Arrange
            ExcelStyle style = new(BackgroundColor: ExcelColor.FromHex("#E0E0E0"), FontColor: ExcelColor.FromHex("#C00000"), Bold: true);
            LinkRow[] rows = [new() { Link = "https://www.remira.com/" }];
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(_options with { RowStyle = _ => style }).CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLStyle cell = package.Worksheet(1).Cell(2, 1).Style;
            cell.Fill.BackgroundColor.Color.ToArgb().Should().Be(Argb("#E0E0E0"));
            cell.Font.Bold.Should().BeTrue();
            cell.Font.FontColor.Color.ToArgb().Should().Be(Color.Blue.ToArgb());
            cell.Font.Underline.Should().Be(XLFontUnderlineValues.Single);
        }

        [Fact]
        public async Task CreateExcelFileAsync_DataTableDbNull_WritesEmptyCell()
        {
            // Arrange
            DataTable table = new();
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Note", typeof(string));
            table.Rows.Add("Anna", DBNull.Value);
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(_options).CreateExcelFileAsync("Report", table, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).Cell(2, 2).IsEmpty().Should().BeTrue();
        }

        [Theory]
        [InlineData(AutoFitMode.None)]
        [InlineData(AutoFitMode.Sample)]
        [InlineData(AutoFitMode.Exact)]
        public async Task CreateExcelFileAsync_DataTableDeletedRow_WritesRemainingRows(AutoFitMode mode)
        {
            // Arrange: the first row is deleted but not yet accepted, so it is still in Rows
            DataTable table = new();
            table.Columns.Add("Name", typeof(string));
            table.Rows.Add("Anna");
            table.Rows.Add("Bruno");
            table.AcceptChanges();
            table.Rows[0].Delete();
            ExcelWriterOptions options = _options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) };
            using MemoryStream output = new();

            // Act
            await new ExcelWriter(options).CreateExcelFileAsync("Report", table, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            IXLWorksheet sheet = package.Worksheet(1);
            sheet.LastRowUsed()!.RowNumber().Should().Be(2);
            sheet.Cell(2, 1).GetText().Should().Be("Bruno");
        }

        [Fact]
        public async Task CreateExcelFileAsync_ColumnNameOverExcelLimit_Throws()
        {
            // Arrange
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", [new string('x', 32_768)], UntypedRows(), output);

            // Assert
            await writing.Should().ThrowAsync<InvalidOperationException>().WithMessage("*32768*");
        }

        [Fact]
        public async Task CreateExcelFileAsync_DocumentProperties_WritesAuthorTitleSubject()
        {
            // Arrange
            ExcelWriterOptions options = _options with { Subject = "Monthly hours" };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", SampleRows(), output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Properties.Author.Should().Be(options.Author);
            package.Properties.Title.Should().Be(options.Title);
            package.Properties.Subject.Should().Be("Monthly hours");
        }

        [Fact]
        public async Task CreateExcelFileAsync_InterfaceDiamondProperty_WritesValueOfDeclaringInterface()
        {
            // Arrange: X is declared as int on IRootX and redeclared as string on IRedeclaredX, so the name alone is ambiguous
            IDiamond[] rows = [new DiamondRow()];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);

            // Assert
            using XLWorkbook package = Reopen(output);
            package.Worksheet(1).Cell(2, 1).GetText().Should().Be("two");
        }
    }

#nullable disable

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

    public class CountRow
    {
        public int Count { get; set; }
    }

    public interface IRootX
    {
        int X { get; }
    }

    public interface IRedeclaredX : IRootX
    {
        new string X { get; }
    }

    public interface IDiamondLeft : IRootX
    {
    }

    public interface IDiamond : IDiamondLeft, IRedeclaredX
    {
    }

    public class DiamondRow : IDiamond
    {
        int IRootX.X => 1;

        string IRedeclaredX.X => "two";
    }
}
