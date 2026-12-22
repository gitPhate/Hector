using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelReaderSheetSelectionShould
{
    static MemoryStream ThreeSheets() => Workbooks.LabelSheets("First", "Second", "Third");

    static async Task<string> ReadLabel(MemoryStream workbook, ExcelWorksheetReadOptions? worksheet = null)
    {
        SequenceRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<SequenceRow>(workbook, worksheet);
        return rows.Single().Label;
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_NoSheetRequested_ReadsFirstSheet()
    {
        using MemoryStream workbook = ThreeSheets();

        (await ReadLabel(workbook)).Should().Be("First");
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_SheetIndex_ReadsSheetAtThatPosition()
    {
        using MemoryStream workbook = ThreeSheets();

        (await ReadLabel(workbook, new() { SheetIndex = 2 })).Should().Be("Third");
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_HiddenSheetBeforeIndex_CountsInTheIndex()
    {
        // Arrange
        using MemoryStream workbook = Workbooks.Build(package =>
        {
            package.Worksheets.Add("Hidden").Visibility = XLWorksheetVisibility.Hidden;
            IXLWorksheet visible = package.Worksheets.Add("Visible");
            visible.Cell(1, 1).Value = "Label";
            visible.Cell(2, 1).Value = "Visible";
        });

        // Act and Assert
        (await ReadLabel(workbook, new() { SheetIndex = 1 })).Should().Be("Visible");
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_SheetNameAndIndex_ReadsSheetByName()
    {
        using MemoryStream workbook = ThreeSheets();

        (await ReadLabel(workbook, new() { SheetIndex = 0, SheetName = "Second" })).Should().Be("Second");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public async Task GetExcelWorksheetAsync_SheetIndexOutOfRange_Throws(int sheetIndex)
    {
        // Arrange
        using MemoryStream workbook = ThreeSheets();

        // Act
        Func<Task> reading = () => ReadLabel(workbook, new() { SheetIndex = sheetIndex });

        // Assert
        await reading.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_UnknownSheetName_Throws()
    {
        // Arrange
        using MemoryStream workbook = ThreeSheets();

        // Act
        Func<Task> reading = () => ReadLabel(workbook, new() { SheetName = "Missing" });

        // Assert
        await reading.Should().ThrowAsync<ArgumentOutOfRangeException>().WithMessage("*'Missing'*");
    }
}
