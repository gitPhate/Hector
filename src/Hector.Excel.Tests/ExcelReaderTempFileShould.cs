using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Testing.Support;

namespace Hector.Excel.Tests;

[Collection(TempDirectoryCollection.Name)]
public sealed class ExcelReaderTempFileShould : IDisposable
{
    readonly RedirectedTempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    static NonSeekableStream TwoRows() => new(Workbooks.Build(package =>
    {
        ClosedXML.Excel.IXLWorksheet sheet = package.Worksheets.Add("Sheet1");
        sheet.Cell(1, 1).Value = "Label";
        sheet.Cell(2, 1).Value = "a";
        sheet.Cell(3, 1).Value = "b";
    }));

    [Fact]
    public async Task GetExcelWorksheetAsync_NonSeekableStream_LeavesNoTempFile()
    {
        // Arrange
        using NonSeekableStream workbook = TwoRows();

        // Act
        SequenceRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<SequenceRow>(workbook);

        // Assert
        rows.Should().HaveCount(2);
        _temp.Files().Should().BeEmpty();
    }

    [Fact]
    public async Task EnumerateExcelWorksheetAsync_StoppedEarlyOnNonSeekableStream_LeavesNoTempFile()
    {
        // Arrange
        using NonSeekableStream workbook = TwoRows();
        List<string> labels = [];

        // Act
        await foreach (SequenceRow row in new ExcelReader().EnumerateExcelWorksheetAsync<SequenceRow>(workbook))
        {
            labels.Add(row.Label);
            break;
        }

        // Assert
        labels.Should().Equal("a");
        _temp.Files().Should().BeEmpty();
    }

    [Fact]
    public void GetSheetNames_NonSeekableStream_LeavesNoTempFile()
    {
        // Arrange
        using NonSeekableStream workbook = TwoRows();

        // Act
        ExcelReader.GetSheetNames(workbook);

        // Assert
        _temp.Files().Should().BeEmpty();
    }
}
