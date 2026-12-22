using System;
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

    class MomentRow
    {
        public DateTime Moment { get; set; }
    }
}
