using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelReaderEarlyDatesShould
{
    static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

    class EarlyDateRow
    {
        // Keeps a row of empty dates from being a blank row, which the reader skips
        public string Label { get; set; } = "row";
        public DateTime Moment { get; set; }
        public DateTime? OptionalMoment { get; set; }
        public DateOnly Day { get; set; }
    }

    [Theory]
    [InlineData(1900, 1, 1)]
    [InlineData(1900, 2, 28)]
    [InlineData(1900, 3, 1)]
    public async Task GetExcelWorksheetAsync_DateInEarly1900_ReadsDateThatWasWritten(int year, int month, int day)
    {
        // Arrange
        DateTime date = new(year, month, day);
        EarlyDateRow[] rows = [new() { Moment = date, OptionalMoment = date, Day = DateOnly.FromDateTime(date) }];
        using MemoryStream workbook = new();
        await new ExcelWriter(_options).CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;

        // Act
        EarlyDateRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<EarlyDateRow>(workbook);

        // Assert
        readBack.Should().BeEquivalentTo(rows);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("59")]
    public async Task GetExcelWorksheetAsync_EarlySerialStoredAsText_ReadsDateExcelShows(string serial)
    {
        // Arrange
        using MemoryStream workbook = new();
        using (XLWorkbook package = new())
        {
            IXLWorksheet sheet = package.Worksheets.Add("Sheet1");
            sheet.Cell(1, 1).Value = "Moment";
            sheet.Cell(2, 1).Value = serial;
            package.SaveAs(workbook);
        }

        workbook.Position = 0;

        // Act
        MomentRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<MomentRow>(workbook);

        // Assert
        DateTime expected = serial == "1" ? new DateTime(1900, 1, 1) : new DateTime(1900, 2, 28);
        rows.Should().BeEquivalentTo([new MomentRow { Moment = expected }]);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_DefaultDates_WrittenAsEmptyCellsAndReadBackAsDefaults()
    {
        // Arrange
        EarlyDateRow[] rows = [new() { Moment = default, OptionalMoment = null, Day = default }];
        using MemoryStream workbook = new();

        // Act
        await new ExcelWriter(_options).CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;
        EarlyDateRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<EarlyDateRow>(workbook);

        // Assert
        using XLWorkbook package = new(new MemoryStream(workbook.ToArray()));
        package.Worksheet(1).Cell(2, 2).IsEmpty().Should().BeTrue();
        package.Worksheet(1).Cell(2, 4).IsEmpty().Should().BeTrue();
        readBack.Should().BeEquivalentTo(rows);
    }

    [Theory]
    [InlineData("1899-12-31T00:00:00", "1899-12-31")]
    [InlineData("1850-01-01T00:00:00", "1850-01-01")]
    [InlineData("1850-01-01T13:30:05", "1850-01-01 13:30:05")]
    [InlineData("0005-03-02T00:00:00", "0005-03-02")]
    public async Task CreateExcelFileAsync_DateBefore1900_WritesIsoTextThatReadsBack(string value, string expectedText)
    {
        // Arrange
        DateTime moment = DateTime.Parse(value, CultureInfo.InvariantCulture);
        MomentRow[] rows = [new() { Moment = moment }];
        using MemoryStream workbook = new();

        // Act
        await new ExcelWriter(_options).CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;
        MomentRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<MomentRow>(workbook);

        // Assert
        using XLWorkbook package = new(new MemoryStream(workbook.ToArray()));
        package.Worksheet(1).Cell(2, 1).GetText().Should().Be(expectedText);
        readBack.Should().BeEquivalentTo(rows);
    }

    [Fact]
    public async Task CreateExcelFileAsync_DateOnlyBefore1900_WritesIsoTextThatReadsBack()
    {
        // Arrange
        DayRow[] rows = [new() { Day = new DateOnly(1850, 1, 1) }];
        using MemoryStream workbook = new();

        // Act
        await new ExcelWriter(_options).CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;
        DayRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<DayRow>(workbook);

        // Assert
        using XLWorkbook package = new(new MemoryStream(workbook.ToArray()));
        package.Worksheet(1).Cell(2, 1).GetText().Should().Be("1850-01-01");
        readBack.Should().BeEquivalentTo(rows);
    }

    class DayRow
    {
        public DateOnly Day { get; set; }
    }

    class MomentRow
    {
        public DateTime Moment { get; set; }
    }
}
