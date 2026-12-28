using ClosedXML.Excel;
using FluentAssertions;
using Hector.Testing.Support;
using System;
using System.IO;

namespace Hector.Excel.Tests;

public class ExcelReaderSheetNamesShould
{
    static readonly string[] _names = ["Second", "Hidden", "First"];

    static MemoryStream Workbook() => Workbooks.Build(package =>
    {
        foreach (string name in _names)
        {
            package.Worksheets.Add(name);
        }

        package.Worksheet("Hidden").Visibility = XLWorksheetVisibility.Hidden;
    });

    [Fact]
    public void GetSheetNames_FilePath_ReturnsEveryNameInWorkbookOrder()
    {
        // Arrange
        using TempFolder folder = new();
        string path = folder.File("names.xlsx");
        File.WriteAllBytes(path, Workbook().ToArray());

        // Act and Assert
        ExcelReader.GetSheetNames(path).Should().Equal(_names);
    }

    [Fact]
    public void GetSheetNames_Stream_ReturnsEveryNameAndLeavesStreamOpen()
    {
        // Arrange
        using MemoryStream workbook = Workbook();

        // Act
        string[] names = ExcelReader.GetSheetNames(workbook);

        // Assert
        names.Should().Equal(_names);
        workbook.CanRead.Should().BeTrue();
    }

    [Fact]
    public void GetSheetNames_NonSeekableStream_ReturnsEveryName()
    {
        // Arrange
        using NonSeekableStream workbook = new(Workbook());

        // Act and Assert
        ExcelReader.GetSheetNames(workbook).Should().Equal(_names);
    }

    [Fact]
    public void GetSheetNames_NonSeekableStagingFails_PropagatesOriginalError()
    {
        // Arrange
        using FailingNonSeekableStream source = new();

        // Act
        Action reading = () => ExcelReader.GetSheetNames(source);

        // Assert
        reading.Should().Throw<IOException>().WithMessage("connection dropped");
    }
}
