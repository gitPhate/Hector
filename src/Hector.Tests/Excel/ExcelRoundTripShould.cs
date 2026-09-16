using FluentAssertions;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelRoundTripShould
    {
        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        [Fact]
        public async Task PreserveEveryMappedTypeThroughAWriteThenReadCycle()
        {
            // Arrange
            AllTypesRow[] rows =
            [
                new()
                {
                    Text = "Reso cliente",
                    IntValue = -42,
                    LongValue = 9_000_000_000L,
                    ShortValue = 123,
                    ByteValue = 200,
                    SByteValue = -100,
                    UIntValue = 123_456u,
                    ULongValue = 987_654_321UL,
                    DoubleValue = 3.25,
                    DecimalValue = 12.5m,
                    BoolValue = true,
                    DateValue = new DateTime(2026, 3, 15),
                    Status = ReportStatus.Approved,
                    Identifier = Guid.NewGuid(),
                    Duration = TimeSpan.FromMinutes(90),
                    Offset = new DateTimeOffset(2026, 3, 15, 10, 30, 0, TimeSpan.FromHours(1)),
                    Initial = 'R',
                    Note = null
                }
            ];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);
            AllTypesRow[] readBack = await ExcelReader.GetExcelWorksheetAsync<AllTypesRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }

        [Fact]
        public async Task EnumerateAnAsyncDataSourceExactlyOnceEvenUnderExactAutoFit()
        {
            // Arrange: AutoFitMode.Exact needs a temp-file write pass to measure widths before the re-zip pass -
            // if it ever re-enumerated the data source for that, this single-use sequence would throw the second time
            ReportRow[] rows = [new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), Hours = 7.5m, Note = "Development" }];
            SingleUseAsyncEnumerable<ReportRow> source = new(rows);
            ExcelWriterOptions options = _options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = () => writer.CreateExcelFileAsync("Report", source, output);

            // Assert
            await writing.Should().NotThrowAsync();
        }

        [Fact]
        public async Task KeepRetainedMemoryFlatWhenStreamingOneMillionRowsRegardlessOfAutoFitMode()
        {
            // Arrange
            const int RowCount = 1_000_000;
            const long GenerousCapBytes = 150 * 1024 * 1024;
            string tempFilePath = Path.GetTempFileName();

            try
            {
                ExcelWriter noneWriter = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.None) });
                ExcelWriter sampleWriter = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Sample) });

                // Act
                long noneRetainedBytes = await MeasureRetainedBytesAsync(async () =>
                {
                    using FileStream stream = new(tempFilePath, FileMode.Create, FileAccess.Write);
                    await noneWriter.CreateExcelFileAsync("Report", GenerateMemoryRows(RowCount).ToAsyncEnumerable(), stream);
                });

                long sampleRetainedBytes = await MeasureRetainedBytesAsync(async () =>
                {
                    using FileStream stream = new(tempFilePath, FileMode.Create, FileAccess.Write);
                    await sampleWriter.CreateExcelFileAsync("Report", GenerateMemoryRows(RowCount).ToAsyncEnumerable(), stream);
                });

                // Assert: a fully-buffered 1,000,000-row write would retain hundreds of MB; a generous cap here
                // still catches a real regression back to buffering the whole sequence, without chasing an exact number
                noneRetainedBytes.Should().BeLessThan(GenerousCapBytes, because: "AutoFitMode.None must stream rows rather than buffering all 1,000,000 of them");
                sampleRetainedBytes.Should().BeLessThan(GenerousCapBytes, because: "AutoFitMode.Sample's bounded sample buffer must not grow with the full row count");
            }
            finally
            {
                File.Delete(tempFilePath);
            }
        }

        static async Task<long> MeasureRetainedBytesAsync(Func<Task> action)
        {
            Collect();
            long before = GC.GetTotalMemory(forceFullCollection: true);

            await action().ConfigureAwait(false);

            Collect();
            long after = GC.GetTotalMemory(forceFullCollection: true);

            return after - before;

            static void Collect()
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
        }

        static IEnumerable<MemoryRow> GenerateMemoryRows(int count)
        {
            DateTime baseDate = new(2026, 1, 1);

            for (int i = 0; i < count; ++i)
            {
                yield return new MemoryRow { Id = i, Name = $"Row {i}", Amount = i * 1.5m, When = baseDate.AddDays(i % 365) };
            }
        }

        /// <summary>
        /// Wraps a data source that can only be enumerated once, to prove the writer never re-enumerates it -
        /// even under AutoFitMode.Exact, whose temp-file write is the only pass over the source.
        /// </summary>
        sealed class SingleUseAsyncEnumerable<T>(IReadOnlyList<T> source) : IAsyncEnumerable<T>
        {
            bool _consumed;

            public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            {
                if (_consumed)
                {
                    throw new InvalidOperationException("This sequence has already been enumerated once.");
                }

                _consumed = true;
                return source.ToAsyncEnumerable().GetAsyncEnumerator(cancellationToken);
            }
        }
    }

#nullable disable

    public class MemoryRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal Amount { get; set; }
        public DateTime When { get; set; }
    }

    public enum ReportStatus
    {
        Pending,
        Approved,
        Rejected
    }

    public class AllTypesRow
    {
        public string Text { get; set; }
        public int IntValue { get; set; }
        public long LongValue { get; set; }
        public short ShortValue { get; set; }
        public byte ByteValue { get; set; }
        public sbyte SByteValue { get; set; }
        public uint UIntValue { get; set; }
        public ulong ULongValue { get; set; }
        public double DoubleValue { get; set; }
        public decimal DecimalValue { get; set; }
        public bool BoolValue { get; set; }
        public DateTime DateValue { get; set; }
        public ReportStatus Status { get; set; }
        public Guid Identifier { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTimeOffset Offset { get; set; }
        public char Initial { get; set; }
        public string Note { get; set; }
    }
}
