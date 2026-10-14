using FluentAssertions;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelIntegrationTests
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
            AllTypesRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<AllTypesRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }

        [Fact]
        public async Task ReadBackAnAttributedTypeThatWasWritten()
        {
            // Arrange
            AttributedRoundTripRow[] rows = [new() { Id = 7, Code = "R01", Note = "kept" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);
            AttributedRoundTripRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<AttributedRoundTripRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }

#if NET6_0_OR_GREATER
        [Fact]
        public async Task ReadBackDateOnlyAndTimeOnlyValues()
        {
            // Arrange
            DateAndTimeRow[] rows =
            [
                new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(10, 30, 15), OptionalDay = new DateOnly(2026, 12, 31), OptionalTime = new TimeOnly(23, 59, 59) },
                new() { Day = new DateOnly(1999, 1, 2), Time = new TimeOnly(0, 0, 0), OptionalDay = null, OptionalTime = null }
            ];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);
            DateAndTimeRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<DateAndTimeRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }
#endif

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

        [Theory]
        [InlineData(AutoFitMode.None)]
        [InlineData(AutoFitMode.Sample)]
        [InlineData(AutoFitMode.Exact)]
        public async Task KeepPeakLiveMemoryFlatWhenStreamingOneMillionRows(AutoFitMode mode)
        {
            // Arrange
            const int RowCount = 1_000_000;
            const long GenerousCapBytes = 32 * 1024 * 1024;
            string tempFilePath = Path.GetTempFileName();

            try
            {
                ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });

                // Act
                long peakRetainedBytes = await MeasurePeakRetainedBytesAsync(async () =>
                {
                    using FileStream stream = new(tempFilePath, FileMode.Create, FileAccess.Write);
                    await writer.CreateExcelFileAsync("Report", GenerateMemoryRows(RowCount).ToAsyncEnumerable(), stream);
                });

                // Assert: streaming peaks around 0.5 MB, while buffering the whole 1,000,000-row sequence peaks around
                // 110 MB, so the 32 MB cap separates the two with room on both sides
                peakRetainedBytes.Should().BeLessThan(GenerousCapBytes, because: $"AutoFitMode.{mode} must stream rows rather than buffering all 1,000,000 of them");
            }
            finally
            {
                File.Delete(tempFilePath);
            }
        }

        const int SampleIntervalMilliseconds = 20;

        // Samples live heap (forced full collection) on a background thread for the whole action and returns the
        // highest reading above the pre-action baseline. Retained-after-the-fact memory would miss a buffer that
        // is garbage by the time the action ends.
        static async Task<long> MeasurePeakRetainedBytesAsync(Func<Task> action)
        {
            Collect();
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
                await action().ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref sampling, false);
                sampler.Join();
            }

            return peak - baseline;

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

#if NET6_0_OR_GREATER
    public class DateAndTimeRow
    {
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; }
        public DateOnly? OptionalDay { get; set; }
        public TimeOnly? OptionalTime { get; set; }
    }
#endif

    public class AttributedRoundTripRow
    {
        [ExcelField("Codice", Order = 5)]
        public string Code { get; set; }

        [ExcelField(1)]
        public int Id { get; set; }

        [ExcelField("Nota")]
        public string Note { get; set; }
    }
}
