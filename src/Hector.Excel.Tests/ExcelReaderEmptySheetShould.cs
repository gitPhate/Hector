using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelReaderEmptySheetShould
{
    // What the writer produces for an empty source without a header row: a sheet without any cell
    static async Task<MemoryStream> EmptySheetAsync()
    {
        MemoryStream workbook = new();
        ExcelWriter writer = new(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report", CreateHeaderRow: false));
        await writer.CreateExcelFileAsync("Report", Array.Empty<ReportRow>(), workbook);
        workbook.Position = 0;
        return workbook;
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_NoHeaderOnSheetWithoutCells_ReturnsEmptyArray()
    {
        // Arrange
        using MemoryStream workbook = await EmptySheetAsync();

        // Act
        ReportRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<ReportRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });

        // Assert
        rows.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HeaderMode.HasHeader)]
    [InlineData(HeaderMode.SkipHeader)]
    public async Task GetExcelWorksheetAsync_ExpectedHeaderOnSheetWithoutCells_Throws(HeaderMode headerMode)
    {
        // Arrange
        using MemoryStream workbook = await EmptySheetAsync();

        // Act
        Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<ReportRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = headerMode }).AsTask();

        // Assert
        await reading.Should().ThrowAsync<NotSupportedException>();
    }
}
