using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Excel.Tests;

[Collection(TempDirectoryCollection.Name)]
public sealed class ExcelWriterFailedWriteShould : IDisposable
{
    readonly RedirectedTempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    static async IAsyncEnumerable<SequenceRow> FailingRows()
    {
        await Task.Yield();
        yield return new SequenceRow { Label = "a" };
        throw new IOException("connection dropped");
    }

    [Fact]
    public async Task CreateExcelFileAsync_SourceFailsInExactMode_PropagatesErrorAndLeavesNoTempFile()
    {
        // Arrange
        ExcelWriter writer = new(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report") with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) });
        using MemoryStream output = new();

        // Act
        Func<Task> writing = () => writer.CreateExcelFileAsync("Report", FailingRows(), output);

        // Assert
        await writing.Should().ThrowAsync<IOException>().WithMessage("connection dropped");
        _temp.Files().Should().BeEmpty();
    }
}
