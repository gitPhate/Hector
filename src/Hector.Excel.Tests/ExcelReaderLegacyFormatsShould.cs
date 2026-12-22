using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Excel.Tests;

// The two workbooks were saved with Excel. From a stream the format is recognised by Hector, from a path by Sylvan.
public sealed class ExcelReaderLegacyFormatsShould : IDisposable
{
    readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    class LegacyRow
    {
        public DateTime Day { get; set; }
        public decimal Amount { get; set; }
    }

    static readonly LegacyRow[] _expected =
    [
        new() { Day = new DateTime(2026, 3, 15), Amount = 12.5m },
        new() { Day = new DateTime(2026, 3, 16), Amount = 0.75m }
    ];

    static Stream Fixture(string fileName) =>
        typeof(ExcelReaderLegacyFormatsShould).Assembly.GetManifestResourceStream(fileName)
        ?? throw new InvalidOperationException($"'{fileName}' is not embedded in the test assembly.");

    [Theory]
    [InlineData("Legacy.xls")]
    [InlineData("Binary.xlsb")]
    public async Task GetExcelWorksheetAsync_LegacyFormatStream_ReadsRows(string fileName)
    {
        // Arrange
        using Stream workbook = Fixture(fileName);

        // Act
        LegacyRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<LegacyRow>(workbook);

        // Assert
        rows.Should().BeEquivalentTo(_expected, options => options.WithStrictOrdering());
    }

    [Theory]
    [InlineData("Legacy.xls")]
    [InlineData("Binary.xlsb")]
    public void GetExcelWorksheet_LegacyFormatFile_ReadsRows(string fileName)
    {
        // Arrange
        string path = _folder.File(fileName);
        using (Stream workbook = Fixture(fileName))
        using (FileStream file = File.Create(path))
        {
            workbook.CopyTo(file);
        }

        // Act
        LegacyRow[] rows = new ExcelReader().GetExcelWorksheet<LegacyRow>(path);

        // Assert
        rows.Should().BeEquivalentTo(_expected, options => options.WithStrictOrdering());
    }
}
