using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Excel.Tests;

// The heap measured is that of the whole process, so no other test may run alongside
[CollectionDefinition(nameof(ExcelWriterMemoryShould), DisableParallelization = true)]
public class ExcelWriterMemoryCollection;

[Collection(nameof(ExcelWriterMemoryShould))]
public sealed class ExcelWriterMemoryShould : IDisposable
{
    const int RowCount = 100_000;

    // Streaming peaks around 0.5 MB and buffering the rows around 11 MB
    const long PeakCapBytes = 4 * 1024 * 1024;

    const int SampleIntervalMilliseconds = 20;

    readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    class MemoryRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public decimal Amount { get; set; }
        public DateTime When { get; set; }
    }

    [Theory]
    [InlineData(AutoFitMode.None, false)]
    [InlineData(AutoFitMode.None, true)]
    [InlineData(AutoFitMode.Sample, false)]
    [InlineData(AutoFitMode.Sample, true)]
    [InlineData(AutoFitMode.Exact, false)]
    [InlineData(AutoFitMode.Exact, true)]
    public async Task CreateExcelFileAsync_StreamedRows_DoesNotBufferThem(AutoFitMode mode, bool untyped)
    {
        // Arrange
        ExcelWriter writer = new(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report") with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });
        await using FileStream stream = new(_folder.File("memory.xlsx"), FileMode.Create, FileAccess.Write);

        // Act
        long peakRetainedBytes = await MeasurePeakRetainedBytesAsync(() => untyped
            ? writer.CreateExcelFileAsync("Report", ["Id", "Name", "Amount", "When"], Rows().Select(r => new object?[] { r.Id, r.Name, r.Amount, r.When }).ToAsyncEnumerable(), stream)
            : writer.CreateExcelFileAsync("Report", Rows().ToAsyncEnumerable(), stream));

        // Assert
        peakRetainedBytes.Should().BeLessThan(PeakCapBytes, because: $"AutoFitMode.{mode} must stream the rows");
    }

    static IEnumerable<MemoryRow> Rows()
    {
        DateTime baseDate = new(2026, 1, 1);

        for (int i = 0; i < RowCount; ++i)
        {
            yield return new MemoryRow { Id = i, Name = $"Row {i}", Amount = i * 1.5m, When = baseDate.AddDays(i % 365) };
        }
    }

    // Samples the live heap (forced full collection) on a background thread for the whole action and returns the highest
    // reading above the baseline. Measuring afterwards would miss a buffer that is garbage by the time the action ends.
    static async Task<long> MeasurePeakRetainedBytesAsync(Func<Task> action)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        long baseline = GC.GetTotalMemory(forceFullCollection: true);
        long peak = baseline;
        bool sampling = true;

        Thread sampler = new(() =>
        {
            while (Volatile.Read(ref sampling))
            {
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true));
                Thread.Sleep(SampleIntervalMilliseconds);
            }
        });

        sampler.Start();
        try
        {
            await action();
        }
        finally
        {
            Volatile.Write(ref sampling, false);
            sampler.Join();
        }

        return peak - baseline;
    }
}
