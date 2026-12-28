using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Testing.Support;
using static Hector.Excel.Tests.Fixtures.Workbooks;

namespace Hector.Excel.Tests;

/// <summary>Streamed sources, which can be read only once, and destinations that cannot seek.</summary>
public class ExcelWriterStreamShould
{
    static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

    static ExcelWriter Writer(AutoFitMode mode, bool createHeaderRow = true) =>
        new(_options with { CreateHeaderRow = createHeaderRow, ColumnWidths = new ColumnWidthOptions(Mode: mode, SampleRows: 2) });

    static SequenceRow[] Rows() => [new() { Label = "a" }, new() { Label = "b" }, new() { Label = "c" }];

    static string[] FirstColumn(MemoryStream written)
    {
        using XLWorkbook package = Reopen(written);
        return package.Worksheet(1).RowsUsed().Select(row => row.Cell(1).GetText()).ToArray();
    }

    sealed class SingleUseSequence<T>(T[] items) : IAsyncEnumerable<T>
    {
        bool _consumed;

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            if (_consumed)
            {
                throw new InvalidOperationException("This sequence has already been enumerated once.");
            }

            _consumed = true;
            return items.ToAsyncEnumerable().GetAsyncEnumerator(cancellationToken);
        }
    }

    public static TheoryData<AutoFitMode, bool> EveryModeAndShape() => new()
    {
        { AutoFitMode.None, false },
        { AutoFitMode.None, true },
        { AutoFitMode.Sample, false },
        { AutoFitMode.Sample, true },
        { AutoFitMode.Exact, false },
        { AutoFitMode.Exact, true },
        { AutoFitMode.Explicit, false },
        { AutoFitMode.Explicit, true }
    };

    [Theory]
    [MemberData(nameof(EveryModeAndShape))]
    public async Task CreateExcelFileAsync_SingleUseSequence_WritesEveryRow(AutoFitMode mode, bool untyped)
    {
        // Arrange
        using MemoryStream output = new();
        SingleUseSequence<SequenceRow> typedRows = new(Rows());
        SingleUseSequence<object?[]> untypedRows = new(Rows().Select(row => new object?[] { row.Label }).ToArray());

        // Act
        await (untyped
            ? Writer(mode).CreateExcelFileAsync("Report", ["Label"], untypedRows, output)
            : Writer(mode).CreateExcelFileAsync("Report", typedRows, output));

        // Assert
        FirstColumn(output).Should().Equal("Label", "a", "b", "c");
    }

    [Theory]
    [InlineData(true, new[] { "Label" })]
    [InlineData(false, new string[0])]
    public async Task CreateExcelFileAsync_EmptyStreamedSourceExactMode_WritesAtMostTheHeader(bool createHeaderRow, string[] expected)
    {
        // Arrange
        using MemoryStream output = new();

        // Act
        await Writer(AutoFitMode.Exact, createHeaderRow).CreateExcelFileAsync("Report", Array.Empty<SequenceRow>().ToAsyncEnumerable(), output);

        // Assert
        FirstColumn(output).Should().Equal(expected);
    }

    [Theory]
    [InlineData(AutoFitMode.None)]
    [InlineData(AutoFitMode.Exact)]
    public async Task CreateExcelFileAsync_NonSeekableDestination_WritesWorkbook(AutoFitMode mode)
    {
        // Arrange
        using MemoryStream output = new();
        using NonSeekableStream destination = new(output);

        // Act
        await Writer(mode).CreateExcelFileAsync("Report", Rows().ToAsyncEnumerable(), destination);

        // Assert
        FirstColumn(output).Should().Equal("Label", "a", "b", "c");
    }
}
