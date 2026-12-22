using System;
using System.IO;
using System.Linq;
using FluentAssertions;

namespace Hector.Excel.Tests;

public sealed class ExcelReaderFilePathShould : IDisposable
{
    readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    string SaveWorkbook()
    {
        string path = _folder.File("labels.xlsx");
        File.WriteAllBytes(path, Workbooks.LabelSheets("First", "Second").ToArray());
        return path;
    }

    [Fact]
    public void GetExcelWorksheet_FilePath_ReturnsRowsOfRequestedSheet()
    {
        // Arrange
        string path = SaveWorkbook();

        // Act
        SequenceRow[] rows = new ExcelReader().GetExcelWorksheet<SequenceRow>(path, new ExcelWorksheetReadOptions { SheetName = "Second" });

        // Assert
        rows.Should().BeEquivalentTo([new SequenceRow { Label = "Second" }]);
    }

    [Fact]
    public void EnumerateExcelWorksheet_EnumerationEnded_ReleasesTheFile()
    {
        // Arrange
        string path = SaveWorkbook();

        // Act
        SequenceRow[] rows = new ExcelReader().EnumerateExcelWorksheet<SequenceRow>(path).ToArray();
        File.Delete(path);

        // Assert
        rows.Should().BeEquivalentTo([new SequenceRow { Label = "First" }]);
        File.Exists(path).Should().BeFalse();
    }
}
