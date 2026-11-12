using FluentAssertions;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    // The temp-file check lists the shared temp directory, so no other test may write there at the same time
    [CollectionDefinition(nameof(ExcelWriterCancellationShould), DisableParallelization = true)]
    public class ExcelWriterCancellationCollection;

    [Collection(nameof(ExcelWriterCancellationShould))]
    public class ExcelWriterCancellationShould
    {
        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        public static IEnumerable<object[]> EveryModeAndSourceShape() =>
            from mode in new[] { AutoFitMode.None, AutoFitMode.Sample, AutoFitMode.Exact }
            from untyped in new[] { false, true }
            select new object[] { mode, untyped };

        [Theory]
        [MemberData(nameof(EveryModeAndSourceShape))]
        public async Task StopWhenCancelledAndLeaveNoTempFileBehind(AutoFitMode mode, bool untyped)
        {
            // Arrange
            string tempDirectory = Path.GetTempPath();
            HashSet<string> filesBefore = [.. Directory.GetFiles(tempDirectory)];
            using CancellationTokenSource cancellation = new();
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });
            using MemoryStream output = new();

            async IAsyncEnumerable<ReportRow> Rows()
            {
                for (int i = 0; i < 1_000; ++i)
                {
                    if (i == 10)
                    {
                        cancellation.Cancel();
                    }

                    yield return new ReportRow { Member = $"m{i}", Date = new DateTime(2026, 1, 1), Hours = i };
                    await Task.Yield();
                }
            }

            async IAsyncEnumerable<object?[]> UntypedRows()
            {
                for (int i = 0; i < 1_000; ++i)
                {
                    if (i == 10)
                    {
                        cancellation.Cancel();
                    }

                    yield return [$"m{i}", new DateTime(2026, 1, 1), (decimal)i];
                    await Task.Yield();
                }
            }

            // Act
            Func<Task> writing = untyped
                ? () => writer.CreateExcelFileAsync("Report", ["Member", "Date", "Hours"], UntypedRows(), output, cancellation.Token)
                : () => writer.CreateExcelFileAsync("Report", Rows(), output, ct: cancellation.Token);

            // Assert
            await writing.Should().ThrowAsync<OperationCanceledException>();
            Directory.GetFiles(tempDirectory).Except(filesBefore).Should().BeEmpty();
        }

        [Theory]
        [MemberData(nameof(EveryModeAndSourceShape))]
        public async Task StopWhenCancelledDuringALaterSheetAndLeaveNoTempFileBehind(AutoFitMode mode, bool untyped)
        {
            // Arrange
            string tempDirectory = Path.GetTempPath();
            HashSet<string> filesBefore = [.. Directory.GetFiles(tempDirectory)];
            using CancellationTokenSource cancellation = new();
            ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });
            using MemoryStream output = new();

            async IAsyncEnumerable<ReportRow> Rows()
            {
                for (int i = 0; i < 1_000; ++i)
                {
                    if (i == 10)
                    {
                        cancellation.Cancel();
                    }

                    yield return new ReportRow { Member = $"m{i}", Date = new DateTime(2026, 1, 1), Hours = i };
                    await Task.Yield();
                }
            }

            async IAsyncEnumerable<object?[]> UntypedRows()
            {
                for (int i = 0; i < 1_000; ++i)
                {
                    if (i == 10)
                    {
                        cancellation.Cancel();
                    }

                    yield return [$"m{i}", new DateTime(2026, 1, 1), (decimal)i];
                    await Task.Yield();
                }
            }

            ExcelSheet[] sheets =
            [
                new ExcelArraySheet<ReportRow>("First", [new ReportRow { Member = "m", Date = new DateTime(2026, 1, 1), Hours = 1 }]),
                untyped
                    ? new ExcelAsyncSheet("Second", ["Member", "Date", "Hours"], UntypedRows())
                    : new ExcelAsyncSheet<ReportRow>("Second", Rows())
            ];

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync(sheets, output, cancellation.Token);

            // Assert
            await writing.Should().ThrowAsync<OperationCanceledException>();
            Directory.GetFiles(tempDirectory).Except(filesBefore).Should().BeEmpty();
        }
    }
}
