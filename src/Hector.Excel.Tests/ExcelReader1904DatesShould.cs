using ClosedXML.Excel;
using FluentAssertions;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Hector.Excel.Tests;

public class ExcelReader1904DatesShould
{
    class DateRow
    {
        public DateTime Moment { get; set; }
        public DateOnly Day { get; set; }
    }

    // The same value in both columns, with or without a date format
    static MemoryStream DateWorkbook(bool use1904, XLCellValue value, bool formatted) =>
        Workbooks.Build(package =>
        {
            package.Use1904DateSystem = use1904;
            IXLWorksheet sheet = package.Worksheets.Add("Sheet1");
            sheet.Cell(1, 1).Value = "Moment";
            sheet.Cell(1, 2).Value = "Day";

            foreach (IXLCell cell in sheet.Range(2, 1, 2, 2).Cells())
            {
                cell.Value = value;
                if (formatted)
                {
                    cell.Style.DateFormat.Format = "yyyy-mm-dd";
                }
            }
        });

    [Theory]
    [InlineData(true, true, "2013-07-07")]
    [InlineData(true, false, "2013-07-07")]
    [InlineData(false, true, "2009-07-06")]
    [InlineData(false, false, "2009-07-06")]
    public async Task GetExcelWorksheetAsync_NumericDate_ReadsDateOfTheWorkbookDateSystem(bool use1904, bool formatted, string expected)
    {
        // Arrange
        using MemoryStream workbook = DateWorkbook(use1904, 40000, formatted);

        // Act
        DateRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<DateRow>(workbook);

        // Assert
        DateOnly day = DateOnly.Parse(expected);
        rows.Should().BeEquivalentTo([new DateRow { Moment = day.ToDateTime(TimeOnly.MinValue), Day = day }]);
    }

    // The 1900 system's nonexistent 29 February must not shift the first serials of the 1904 system
    [Theory]
    [InlineData(0, "1904-01-01")]
    [InlineData(1, "1904-01-02")]
    [InlineData(59, "1904-02-29")]
    [InlineData(60, "1904-03-01")]
    public async Task GetExcelWorksheetAsync_EarlySerialIn1904Workbook_ReadsDateExcelShows(int serial, string expected)
    {
        // Arrange
        using MemoryStream workbook = DateWorkbook(use1904: true, serial, formatted: false);

        // Act
        DateRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<DateRow>(workbook);

        // Assert
        DateOnly day = DateOnly.Parse(expected);
        rows.Should().BeEquivalentTo([new DateRow { Moment = day.ToDateTime(TimeOnly.MinValue), Day = day }]);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_SerialStoredAsTextIn1904Workbook_ReadsDateOfThe1904System()
    {
        // Arrange
        using MemoryStream workbook = DateWorkbook(use1904: true, "40000.5", formatted: false);

        // Act
        MomentRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<MomentRow>(workbook);

        // Assert
        rows.Should().BeEquivalentTo([new MomentRow { Moment = new DateTime(2013, 7, 7, 12, 0, 0) }]);
    }

    class OffsetRow
    {
        public DateTimeOffset Moment { get; set; }
        public TimeSpan Day { get; set; }
    }

    // A duration counts no date, so the date system does not move it
    [Fact]
    public async Task GetExcelWorksheetAsync_UnformattedNumberIn1904Workbook_ShiftsDateTimeOffsetButNotTimeSpan()
    {
        // Arrange
        using MemoryStream workbook = DateWorkbook(use1904: true, 40000.5, formatted: false);

        // Act
        OffsetRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<OffsetRow>(workbook);

        // Assert
        rows.Should().BeEquivalentTo(
        [
            new OffsetRow { Moment = new DateTimeOffset(new DateTime(2013, 7, 7, 12, 0, 0)), Day = TimeSpan.FromDays(40000.5) }
        ]);
    }

    class MomentRow
    {
        public DateTime Moment { get; set; }
    }
}
