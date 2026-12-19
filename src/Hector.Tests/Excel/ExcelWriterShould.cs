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

            ReportRow[] readBack = ExcelReader.GetExcelWorksheet<ReportRow>(new MemoryStream(output.ToArray()), HeaderMode.NoHeader);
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
                cell.Hyperlink.Should().NotBeNull();
                cell.Hyperlink!.AbsoluteUri.Should().Be(cellText);
                cell.Text.Should().Be(cellText, because: "the link must stay readable as plain text");
            }
            else
            {
                cell.Hyperlink.Should().BeNull();
                cell.Value.Should().Be(cellText);
            }
        }

        [Fact]
        public async Task RoundTripDataThroughTheStreamingApiAndTheReader()
        {
            // Arrange
            ReportRow[] rows = SampleRows();
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            using (ExcelFile file = writer.Open(output))
            {
                ExcelSheet sheet = file.CreateExcelSheet<ReportRow>("Report");
                foreach (ReportRow row in rows)
                {
                    sheet.WriteRow(row);
                }

                sheet.Save();
                await file.SaveAsync();
            }

            ReportRow[] readBack = ExcelReader.GetExcelWorksheet<ReportRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
        }
    }

#nullable disable

    public class ReportRow
    {
        public string Member { get; set; }
        public DateTime Date { get; set; }
        public decimal Hours { get; set; }
        public string Note { get; set; }
    }

    public class LinkRow
    {
        public string Link { get; set; }
    }
}
