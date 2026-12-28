using FluentAssertions;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Hector.Excel.Tests;

/// <summary>What the writer writes, the reader gives back.</summary>
public class ExcelRoundTripShould
{
    static async Task<T[]> RoundTripAsync<T>(T[] rows)
    {
        using MemoryStream workbook = new();
        await new ExcelWriter(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report")).CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;
        return await new ExcelReader().GetExcelWorksheetAsync<T>(workbook);
    }

    class AllTypesRow
    {
        public string? Text { get; set; }
        public int IntValue { get; set; }
        public long LongValue { get; set; }
        public short ShortValue { get; set; }
        public ushort UShortValue { get; set; }
        public byte ByteValue { get; set; }
        public sbyte SByteValue { get; set; }
        public uint UIntValue { get; set; }
        public ulong ULongValue { get; set; }
        public float FloatValue { get; set; }
        public double DoubleValue { get; set; }
        public decimal DecimalValue { get; set; }
        public bool BoolValue { get; set; }
        public DateTime DateValue { get; set; }
        public DateTime? OptionalDate { get; set; }
        public Colour Colour { get; set; }
        public Guid Identifier { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTimeOffset Offset { get; set; }
        public char Initial { get; set; }
        public string? Note { get; set; }
    }

    public interface INamedRow
    {
        string? Name { get; }
    }

    public interface INumberedRow : INamedRow
    {
        int Number { get; }
    }

    class NumberedRow : INumberedRow
    {
        public string? Name { get; set; }
        public int Number { get; set; }
    }

    [Fact]
    public async Task CreateExcelFileAsync_InterfaceRows_WritesInheritedColumns()
    {
        // Arrange
        INumberedRow[] rows = [new NumberedRow { Name = "seven", Number = 7 }];
        using MemoryStream workbook = new();

        // Act
        await new ExcelWriter(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report")).CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;
        NumberedRow[] result = await new ExcelReader().GetExcelWorksheetAsync<NumberedRow>(workbook);

        // Assert
        result.Should().BeEquivalentTo(rows);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_EveryMappedType_GivesBackWrittenValues()
    {
        // Arrange
        AllTypesRow[] rows =
        [
            new()
            {
                Text = "Perché è già l'ora? <&> \"quote\" 😀\nsecond line",
                IntValue = -42,
                LongValue = 9_000_000_000L,
                ShortValue = -123,
                UShortValue = 1234,
                ByteValue = 200,
                SByteValue = -100,
                UIntValue = 123_456u,
                ULongValue = 987_654_321UL,
                FloatValue = 1.5f,
                DoubleValue = 3.25,
                DecimalValue = 12.5m,
                BoolValue = true,
                DateValue = new DateTime(2026, 3, 15),
                OptionalDate = new DateTime(2026, 3, 18),
                Colour = Colour.Green,
                Identifier = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301"),
                Duration = TimeSpan.FromMinutes(90),
                Offset = new DateTimeOffset(2026, 3, 15, 10, 30, 0, TimeSpan.FromHours(1)),
                Initial = 'R',
                Note = null
            }
        ];

        // Act and Assert
        (await RoundTripAsync(rows)).Should().BeEquivalentTo(rows);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_DateOnlyAndTimeOnly_GivesBackWrittenValues()
    {
        // Arrange
        DateAndTimeRow[] rows =
        [
            new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(10, 30, 15), OptionalDay = new DateOnly(2026, 12, 31), OptionalTime = new TimeOnly(23, 59, 59) },
            new() { Day = new DateOnly(1999, 1, 2), Time = new TimeOnly(0, 0, 0), OptionalDay = null, OptionalTime = null }
        ];

        // Act and Assert
        (await RoundTripAsync(rows)).Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
    }

    class OffsetRow
    {
        public DateTimeOffset Moment { get; set; }
        public DateTimeOffset? OptionalMoment { get; set; }
    }

    [Theory]
    [InlineData("2026-01-02T03:04:05.678+02:00")]
    [InlineData("2026-01-02T03:04:05.1234567-05:30")]
    [InlineData("2026-01-02T03:04:05+00:00")]
    [InlineData("0001-01-01T00:00:00.001+00:00")]
    public async Task GetExcelWorksheetAsync_DateTimeOffset_KeepsFractionsOfSecondAndOffset(string value)
    {
        // Arrange
        DateTimeOffset moment = DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

        // Act
        OffsetRow[] readBack = await RoundTripAsync<OffsetRow>([new() { Moment = moment, OptionalMoment = moment }]);

        // Assert
        OffsetRow row = readBack.Single();
        row.Moment.Should().BeExactly(moment);
        row.OptionalMoment!.Value.Should().BeExactly(moment);
    }

    class TwoTextRow
    {
        public string? A { get; set; }
        public string? B { get; set; }
    }

    [Theory]
    [InlineData(HeaderMode.NoHeader, 0)]
    [InlineData(HeaderMode.SkipHeader, 1)]
    public async Task GetExcelWorksheetAsync_HeaderlessFileWithShortFirstRow_GivesBackWrittenValues(HeaderMode headerMode, int skippedRows)
    {
        // Arrange: the writer leaves the last cell of the first row out, since its value is null
        TwoTextRow[] rows = [new() { A = "a", B = null }, new() { A = "b", B = "c" }];
        using MemoryStream workbook = new();
        ExcelWriter writer = new(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report", CreateHeaderRow: false));
        await writer.CreateExcelFileAsync("Report", rows, workbook);
        workbook.Position = 0;

        // Act
        TwoTextRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<TwoTextRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = headerMode });

        // Assert
        readBack.Should().BeEquivalentTo(rows.Skip(skippedRows), options => options.WithStrictOrdering());
    }

    class AttributedRow
    {
        [ExcelField("Codice", Order = 5)]
        public string? Code { get; set; }

        [ExcelField(1)]
        public int Id { get; set; }

        [ExcelField("Nota")]
        public string? Note { get; set; }
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_AttributedClass_GivesBackWrittenValues()
    {
        // Arrange
        AttributedRow[] rows = [new() { Id = 7, Code = "R01", Note = "kept" }];

        // Act and Assert
        (await RoundTripAsync(rows)).Should().BeEquivalentTo(rows);
    }
}
