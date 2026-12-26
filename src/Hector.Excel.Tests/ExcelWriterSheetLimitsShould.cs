using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using FluentAssertions;

namespace Hector.Excel.Tests;

public sealed class ExcelWriterSheetLimitsShould
{
    const int MaxRows = 1_048_576;
    const int MaxColumns = 16_384;

    static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

    static string[] ColumnNames(int count) => Enumerable.Range(1, count).Select(i => $"C{i}").ToArray();

    static async IAsyncEnumerable<object?[]> Rows(int count, int columns = 1)
    {
        await Task.Yield();
        object?[] values = new object?[columns];

        for (int i = 0; i < count; ++i)
        {
            yield return values;
        }
    }

    static int CountElements(MemoryStream written, string elementName)
    {
        using ZipArchive archive = new(new MemoryStream(written.ToArray()), ZipArchiveMode.Read);
        using Stream sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        using XmlReader reader = XmlReader.Create(sheet);

        int count = 0;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == elementName)
            {
                count++;
            }
        }

        return count;
    }

    [Fact]
    public async Task CreateExcelFileAsync_TooManyColumns_ThrowsBeforeWritingAnything()
    {
        // Arrange
        ExcelWriter writer = new(_options);
        using MemoryStream output = new();
        ExcelSheet[] sheets =
        [
            new ExcelAsyncSheet("First", ColumnNames(1), Rows(1)),
            new ExcelAsyncSheet("Wide", ColumnNames(MaxColumns + 1), Rows(0))
        ];

        // Act
        Func<Task> writing = () => writer.CreateExcelFileAsync(sheets, output);

        // Assert
        (await writing.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*'Wide'*16385*16384*");
        output.Length.Should().Be(0);
    }

    [Fact]
    public async Task CreateExcelFileAsync_ColumnsAtLimit_Writes()
    {
        // Arrange
        ExcelWriter writer = new(_options);
        using MemoryStream output = new();

        // Act
        await writer.CreateExcelFileAsync("Report", ColumnNames(MaxColumns), Rows(1, MaxColumns), output);

        // Assert
        CountElements(output, "c").Should().Be(2 * MaxColumns);
    }

    // The streaming source with sampled widths and the materialised one write their rows through different loops
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateExcelFileAsync_HeaderAndRowsOverLimit_Throws(bool streaming)
    {
        // Arrange
        ExcelWriter writer = new(_options with { ColumnWidths = streaming ? new ColumnWidthOptions(Mode: AutoFitMode.Sample) : null });
        using MemoryStream output = new();

        // Act
        Func<Task> writing = () => streaming
            ? writer.CreateExcelFileAsync("Report", ColumnNames(1), Rows(MaxRows), output)
            : writer.CreateExcelFileAsync("Report", Enumerable.Repeat(new SequenceRow(), MaxRows).ToArray(), output);

        // Assert
        (await writing.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*'Report'*1048576*header*");
    }

    [Theory]
    [InlineData(true, MaxRows - 1)]
    [InlineData(false, MaxRows)]
    public async Task CreateExcelFileAsync_RowsAtLimit_Writes(bool createHeaderRow, int dataRows)
    {
        // Arrange
        ExcelWriter writer = new(_options with { CreateHeaderRow = createHeaderRow });
        using MemoryStream output = new();

        // Act
        await writer.CreateExcelFileAsync("Report", ColumnNames(1), Rows(dataRows), output);

        // Assert
        CountElements(output, "row").Should().Be(MaxRows);
    }
}
