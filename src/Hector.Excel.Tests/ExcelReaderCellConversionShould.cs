using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelReaderCellConversionShould
{
    const string GuidText = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";

    class ValueRow<T>
    {
        // Keeps the row from looking blank when the value cell is null
        public int Id { get; set; }
        public T? Value { get; set; }
    }

    static async Task<T?> ReadCell<T>(object? cell, ExcelReaderOptions? options = null)
    {
        using MemoryStream workbook = new();
        using (XLWorkbook package = new())
        {
            IXLWorksheet sheet = package.Worksheets.Add("Sheet1");
            sheet.Cell(1, 1).Value = "Id";
            sheet.Cell(1, 2).Value = "Value";
            sheet.Cell(2, 1).Value = 1;
            sheet.Cell(2, 2).Value = XLCellValue.FromObject(cell);
            package.SaveAs(workbook);
        }

        workbook.Position = 0;
        ValueRow<T>[] rows = await new ExcelReader(options).GetExcelWorksheetAsync<ValueRow<T>>(workbook);
        return rows.Single().Value;
    }

    // ---- empty cells ----

    [Fact]
    public async Task GetExcelWorksheetAsync_EmptyCellForValueType_ReturnsDefault() =>
        (await ReadCell<int>(null)).Should().Be(0);

    [Fact]
    public async Task GetExcelWorksheetAsync_EmptyCellForNullableInt_ReturnsNull() =>
        (await ReadCell<int?>(null)).Should().BeNull();

    [Fact]
    public async Task GetExcelWorksheetAsync_EmptyCellForString_ReturnsNull() =>
        (await ReadCell<string>(null)).Should().BeNull();

    [Fact]
    public async Task GetExcelWorksheetAsync_EmptyCellForNullableDateTime_ReturnsNull() =>
        (await ReadCell<DateTime?>(null)).Should().BeNull();

    [Fact]
    public async Task GetExcelWorksheetAsync_EmptyCellForNullableEnum_ReturnsNull() =>
        (await ReadCell<Colour?>(null)).Should().BeNull();

    // ---- numbers, booleans, text ----

    [Theory]
    [InlineData(42.0)]
    [InlineData("42")]
    public async Task GetExcelWorksheetAsync_NumberOrTextCellForInt_ReturnsNumber(object cell)
    {
        (await ReadCell<int>(cell)).Should().Be(42);
        (await ReadCell<int?>(cell)).Should().Be(42);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForInt_ReturnsDefault() =>
        (await ReadCell<int>("abc")).Should().Be(0);

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForNullableInt_ReturnsNull() =>
        (await ReadCell<int?>("abc")).Should().BeNull();

    [Theory]
    [InlineData(9_000_000_000.0)]
    [InlineData("9000000000")]
    public async Task GetExcelWorksheetAsync_NumberOrTextCellForLong_ReturnsNumber(object cell) =>
        (await ReadCell<long>(cell)).Should().Be(9_000_000_000L);

    [Theory]
    [InlineData(1.5)]
    [InlineData("1.5")]
    public async Task GetExcelWorksheetAsync_NumberOrTextCellForFloat_ReturnsNumber(object cell) =>
        (await ReadCell<float>(cell)).Should().Be(1.5f);

    [Theory]
    [InlineData(12.5)]
    [InlineData("12.5")]
    public async Task GetExcelWorksheetAsync_NumberOrTextCellForDecimal_ReturnsNumber(object cell) =>
        (await ReadCell<decimal>(cell)).Should().Be(12.5m);

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForDecimal_ReturnsDefault() =>
        (await ReadCell<decimal>("abc")).Should().Be(0m);

    [Theory]
    [InlineData(true)]
    [InlineData("true")]
    public async Task GetExcelWorksheetAsync_BooleanOrTextCellForBool_ReturnsValue(object cell) =>
        (await ReadCell<bool>(cell)).Should().BeTrue();

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForBool_ReturnsDefault() =>
        (await ReadCell<bool>("nope")).Should().BeFalse();

    [Theory]
    [InlineData("abc", "abc")]
    [InlineData(42.0, "42")]
    public async Task GetExcelWorksheetAsync_AnyCellForString_ReturnsText(object cell, string expected) =>
        (await ReadCell<string>(cell)).Should().Be(expected);

    [Fact]
    public async Task GetExcelWorksheetAsync_TextCellForChar_ReturnsCharacter() =>
        (await ReadCell<char>("R")).Should().Be('R');

    // ---- Guid, TimeSpan, DateTimeOffset ----

    [Fact]
    public async Task GetExcelWorksheetAsync_TextCellForGuid_ReturnsGuid()
    {
        (await ReadCell<Guid>(GuidText)).Should().Be(Guid.Parse(GuidText));
        (await ReadCell<Guid?>(GuidText)).Should().Be(Guid.Parse(GuidText));
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForGuid_ReturnsDefault() =>
        (await ReadCell<Guid>("not-a-guid")).Should().Be(Guid.Empty);

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForNullableGuid_ReturnsNull() =>
        (await ReadCell<Guid?>("not-a-guid")).Should().BeNull();

    [Fact]
    public async Task GetExcelWorksheetAsync_TextCellForTimeSpan_ReturnsDuration()
    {
        (await ReadCell<TimeSpan>("01:30:00")).Should().Be(TimeSpan.FromMinutes(90));
        (await ReadCell<TimeSpan?>("01:30:00")).Should().Be(TimeSpan.FromMinutes(90));
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForTimeSpan_ReturnsDefault() =>
        (await ReadCell<TimeSpan>("not-a-timespan")).Should().Be(TimeSpan.Zero);

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForNullableTimeSpan_ReturnsNull() =>
        (await ReadCell<TimeSpan?>("not-a-timespan")).Should().BeNull();

    [Fact]
    public async Task GetExcelWorksheetAsync_TextCellForDateTimeOffset_ReturnsValueWithOffset()
    {
        DateTimeOffset expected = new(2026, 1, 10, 10, 0, 0, TimeSpan.FromHours(1));

        (await ReadCell<DateTimeOffset>("2026-01-10T10:00:00+01:00")).Should().Be(expected);
        (await ReadCell<DateTimeOffset?>("2026-01-10T10:00:00+01:00")).Should().Be(expected);
    }

    // Files written before fractions of a second were kept
    [Fact]
    public async Task GetExcelWorksheetAsync_TextCellWrittenWithoutFractionsForDateTimeOffset_ReturnsValueWithOffset() =>
        (await ReadCell<DateTimeOffset>("01/02/2026 03:04:05 +02:00")).Should().BeExactly(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)));

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForDateTimeOffset_ReturnsDefault() =>
        (await ReadCell<DateTimeOffset>("not-a-date")).Should().Be(default(DateTimeOffset));

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForNullableDateTimeOffset_ReturnsNull() =>
        (await ReadCell<DateTimeOffset?>("not-a-date")).Should().BeNull();

    [Theory]
    [InlineData(0.5, "12:00:00")]
    [InlineData(2.0, "2.00:00:00")]
    [InlineData(1.25, "1.06:00:00")]
    [InlineData(-0.5, "-12:00:00")]
    // Not exact in binary: truncated instead of rounded, these come out short
    [InlineData(23 / 1440.0, "00:23:00")]
    [InlineData(-23 / 1440.0, "-00:23:00")]
    [InlineData(40000 + (23 / 1440.0), "40000.00:23:00")]
    public async Task GetExcelWorksheetAsync_NumberCellForTimeSpan_ReadsNumberAsDays(double cell, string expected)
    {
        TimeSpan duration = TimeSpan.Parse(expected, CultureInfo.InvariantCulture);

        (await ReadCell<TimeSpan>(cell)).Should().Be(duration);
        (await ReadCell<TimeSpan?>(cell)).Should().Be(duration);
    }

    [Theory]
    [InlineData(46096.0, "2026-03-15T00:00:00")]
    [InlineData(46096.5, "2026-03-15T12:00:00")]
    public async Task GetExcelWorksheetAsync_NumberCellForDateTimeOffset_ReadsDateSerialAsLocalTime(double cell, string expected)
    {
        DateTimeOffset date = new(DateTime.Parse(expected, CultureInfo.InvariantCulture));

        (await ReadCell<DateTimeOffset>(cell)).Should().BeExactly(date);
        (await ReadCell<DateTimeOffset?>(cell)).Should().Be(date);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_TimeCellForTimeSpan_ReturnsDuration() =>
        (await ReadCell<TimeSpan>(TimeSpan.FromHours(12))).Should().Be(TimeSpan.FromHours(12));

    [Fact]
    public async Task GetExcelWorksheetAsync_DateCellForDateTimeOffset_ReturnsLocalTime()
    {
        DateTime date = new(2026, 3, 15, 12, 0, 0);

        (await ReadCell<DateTimeOffset>(date)).Should().BeExactly(new DateTimeOffset(date));
    }

    // ---- enums ----

    [Theory]
    [InlineData("Red", Colour.Red)]
    [InlineData("Green", Colour.Green)]
    [InlineData(1.0, Colour.Green)]
    public async Task GetExcelWorksheetAsync_NameOrNumberCellForEnum_ReturnsValue(object cell, Colour expected)
    {
        (await ReadCell<Colour>(cell)).Should().Be(expected);
        (await ReadCell<Colour?>(cell)).Should().Be(expected);
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_EnumNameInWrongCase_GoesToConversionErrorHandler()
    {
        // Arrange
        List<object?> rejected = [];
        ExcelReaderOptions options = new()
        {
            ConversionErrorHandler = (error, _) =>
            {
                rejected.Add(error.CellValue);
                return Colour.Red;
            }
        };

        // Act
        await ReadCell<Colour>("green", options);

        // Assert
        rejected.Should().Equal("green");
    }

    // ---- dates and times ----

    [Theory]
    [InlineData(46096.0, "2026-03-15T00:00:00")]
    [InlineData("46096", "2026-03-15T00:00:00")]
    [InlineData("46096.5", "2026-03-15T12:00:00")]
    [InlineData("2026-03-15", "2026-03-15T00:00:00")]
    public async Task GetExcelWorksheetAsync_SerialOrIsoCellForDateTime_ReturnsDate(object cell, string expected)
    {
        DateTime date = DateTime.Parse(expected, CultureInfo.InvariantCulture);

        (await ReadCell<DateTime>(cell)).Should().Be(date);
        (await ReadCell<DateTime?>(cell)).Should().Be(date);
    }

    [Theory]
    [InlineData("not-a-date")]
    [InlineData("1e10")]
    [InlineData("-657435")]
    [InlineData("2958466")]
    public async Task GetExcelWorksheetAsync_UnparseableCellForDateTime_ReturnsDefault(string cell) =>
        (await ReadCell<DateTime>(cell)).Should().Be(default(DateTime));

    [Fact]
    public async Task GetExcelWorksheetAsync_UnparseableCellForNullableDateTime_ReturnsNull() =>
        (await ReadCell<DateTime?>("not-a-date")).Should().BeNull();

    public static TheoryData<object> DayCells() => [46096.0, "2026-03-15", new DateTime(2026, 3, 15)];

    [Theory]
    [MemberData(nameof(DayCells))]
    public async Task GetExcelWorksheetAsync_NumberTextOrDateCellForDateOnly_ReturnsDay(object cell) =>
        (await ReadCell<DateOnly>(cell)).Should().Be(new DateOnly(2026, 3, 15));

    public static TheoryData<object> TimeCells() => [0.5, "12:00:00", TimeSpan.FromHours(12)];

    [Theory]
    [MemberData(nameof(TimeCells))]
    public async Task GetExcelWorksheetAsync_NumberTextOrTimeCellForTimeOnly_ReturnsTimeOfDay(object cell) =>
        (await ReadCell<TimeOnly>(cell)).Should().Be(new TimeOnly(12, 0, 0));

    [Fact]
    public async Task GetExcelWorksheetAsync_NumberCellNotExactInBinaryForTimeOnly_ReturnsWholeMinute() =>
        (await ReadCell<TimeOnly>(23 / 1440.0)).Should().Be(new TimeOnly(0, 23, 0));
}
