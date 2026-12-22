using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests
{
    [Collection(TempDirectoryCollection.Name)]
    public sealed class ExcelWriterCancellationShould : IDisposable
    {
        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        readonly RedirectedTempDirectory _temp = new();

        public void Dispose() => _temp.Dispose();

        public static IEnumerable<object[]> EveryModeAndSourceShape() =>
            from mode in new[] { AutoFitMode.None, AutoFitMode.Sample, AutoFitMode.Exact }
            from untyped in new[] { false, true }
            select new object[] { mode, untyped };

        [Theory]
        [MemberData(nameof(EveryModeAndSourceShape))]
        public async Task CreateExcelFileAsync_Cancelled_ThrowsAndLeavesNoTempFile(AutoFitMode mode, bool untyped)
        {
            // Arrange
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
            _temp.Files().Should().BeEmpty();
        }

        [Theory]
        [MemberData(nameof(EveryModeAndSourceShape))]
        public async Task CreateExcelFileAsync_CancelledDuringLaterSheet_ThrowsAndLeavesNoTempFile(AutoFitMode mode, bool untyped)
        {
            // Arrange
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
            _temp.Files().Should().BeEmpty();
        }

        [Theory]
        [InlineData(AutoFitMode.None, false)]
        [InlineData(AutoFitMode.None, true)]
        [InlineData(AutoFitMode.Sample, false)]
        [InlineData(AutoFitMode.Sample, true)]
        [InlineData(AutoFitMode.Exact, false)]
        [InlineData(AutoFitMode.Exact, true)]
        public async Task CreateExcelFileAsync_CancelledOnMaterialisedSource_StopsAtThatRow(AutoFitMode mode, bool dataTable)
        {
            // Arrange: without a header row, RowStyle is called once per data row
            const int cancelledRow = 10;
            using CancellationTokenSource cancellation = new();
            List<int> rowsStyled = [];
            ExcelWriter writer = new(_options with
            {
                CreateHeaderRow = false,
                ColumnWidths = new ColumnWidthOptions(Mode: mode),
                RowStyle = row =>
                {
                    rowsStyled.Add(row);
                    if (row == cancelledRow)
                    {
                        cancellation.Cancel();
                    }

                    return null;
                }
            });
            ReportRow[] rows = Enumerable.Range(0, 1_000).Select(i => new ReportRow { Member = $"m{i}" }).ToArray();
            DataTable table = new();
            table.Columns.Add("Member", typeof(string));
            foreach (ReportRow row in rows)
            {
                table.Rows.Add(row.Member);
            }

            using MemoryStream output = new();

            // Act
            Func<Task> writing = dataTable
                ? () => writer.CreateExcelFileAsync("Report", table, output, ct: cancellation.Token)
                : () => writer.CreateExcelFileAsync("Report", rows, output, ct: cancellation.Token);

            // Assert
            await writing.Should().ThrowAsync<OperationCanceledException>();
            rowsStyled.Max().Should().Be(cancelledRow);
        }
    }
}
