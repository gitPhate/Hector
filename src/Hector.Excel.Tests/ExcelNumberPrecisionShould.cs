using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using SpreadCheetah;

namespace Hector.Excel.Tests;

/// <summary>A numeric cell keeps 15 significant digits: a number with more is never written rounded.</summary>
public class ExcelNumberPrecisionShould
{
    static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

    class NumberRow<T>
    {
        public T Value { get; set; } = default!;
    }

    public static TheoryData<string> DecimalsWithinLimit =>
        ["999999999999999", "-9999999999999.99", "1234567890.12345", "0.000000000000000001", "1.500000000000000000000", "100000000000000000", "123456789012345000"];

    public static TheoryData<long> LongsWithinLimit =>
        [999_999_999_999_999L, -999_999_999_999_999L, 100_000_000_000_000_000L, 123_456_789_012_345_000L, -123_456_789_012_345_000L, 999_999_999_999_999_000L];

    public static TheoryData<string> DecimalsBeyondLimit =>
        ["1234567890123456", "12345678901234.56", "99999999999999.99", "-99999999999999.99", "0.3333333333333333333333333333", "79228162514264337593543950335"];

    public static TheoryData<long> LongsBeyondLimit =>
        [1_000_000_000_000_001L, 9_007_199_254_740_993L, 123_456_789_012_345_678L, long.MaxValue, long.MinValue];

    static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    static async Task<MemoryStream> WriteAsync<T>(T value, ExcelWriterOptions options)
    {
        MemoryStream workbook = new();
        await new ExcelWriter(options).CreateExcelFileAsync("Report", [new NumberRow<T> { Value = value }], workbook);
        workbook.Position = 0;
        return workbook;
    }

    static async Task AssertNumericRoundTripAsync<T>(T value)
    {
        using MemoryStream workbook = await WriteAsync(value, _options);

        using (XLWorkbook written = new(workbook))
        {
            written.Worksheet(1).Cell(2, 1).DataType.Should().Be(XLDataType.Number);
        }

        workbook.Position = 0;
        NumberRow<T>[] read = await new ExcelReader().GetExcelWorksheetAsync<NumberRow<T>>(workbook);

        read.Should().ContainSingle().Which.Value.Should().Be(value);
    }

    static async Task AssertTextRoundTripAsync<T>(T value)
    {
        using MemoryStream workbook = await WriteAsync(value, _options with { WriteHighPrecisionNumbersAsText = true });

        using (XLWorkbook written = new(workbook))
        {
            IXLCell cell = written.Worksheet(1).Cell(2, 1);
            cell.DataType.Should().Be(XLDataType.Text);
            cell.GetString().Should().Be(Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        workbook.Position = 0;
        NumberRow<T>[] read = await new ExcelReader().GetExcelWorksheetAsync<NumberRow<T>>(workbook);

        read.Should().ContainSingle().Which.Value.Should().Be(value);
    }

    [Theory]
    [MemberData(nameof(DecimalsWithinLimit))]
    public Task CreateExcelFileAsync_DecimalWithinLimit_WritesNumber(string value) =>
        AssertNumericRoundTripAsync(Parse(value));

    [Theory]
    [MemberData(nameof(LongsWithinLimit))]
    public Task CreateExcelFileAsync_LongWithinLimit_WritesNumber(long value) =>
        AssertNumericRoundTripAsync(value);

    [Theory]
    [InlineData(9_223_372_036_854_780_000UL)]
    [InlineData(18_446_744_073_709_500_000UL)]
    public Task CreateExcelFileAsync_ULongAboveLongMaxValueWithinLimit_WritesNumber(ulong value) =>
        AssertNumericRoundTripAsync(value);

    [Theory]
    [MemberData(nameof(DecimalsBeyondLimit))]
    public Task CreateExcelFileAsync_DecimalBeyondLimit_WritesTextWhenEnabled(string value) =>
        AssertTextRoundTripAsync(Parse(value));

    [Theory]
    [MemberData(nameof(LongsBeyondLimit))]
    public Task CreateExcelFileAsync_LongBeyondLimit_WritesTextWhenEnabled(long value) =>
        AssertTextRoundTripAsync(value);

    [Fact]
    public Task CreateExcelFileAsync_ULongBeyondLimit_WritesTextWhenEnabled() =>
        AssertTextRoundTripAsync(ulong.MaxValue);

    [Fact]
    public async Task CreateExcelFileAsync_DataTableNumberBeyondLimit_WritesTextWhenEnabled()
    {
        using DataTable table = new();
        table.Columns.Add("Value", typeof(object));
        table.Rows.Add(9_007_199_254_740_993L);
        using MemoryStream workbook = new();

        await new ExcelWriter(_options with { WriteHighPrecisionNumbersAsText = true }).CreateExcelFileAsync("Report", table, workbook);

        using XLWorkbook written = new(workbook);
        IXLCell cell = written.Worksheet(1).Cell(2, 1);
        cell.DataType.Should().Be(XLDataType.Text);
        cell.GetString().Should().Be("9007199254740993");
    }

    [Fact]
    public async Task CreateExcelFileAsync_DoubleBeyondLimit_WritesNumber()
    {
        using MemoryStream workbook = await WriteAsync(1.0 / 3, _options);

        using XLWorkbook written = new(workbook);
        written.Worksheet(1).Cell(2, 1).DataType.Should().Be(XLDataType.Number);
    }

    [Theory]
    [MemberData(nameof(DecimalsBeyondLimit))]
    public async Task CreateExcelFileAsync_DecimalBeyondLimit_ThrowsByDefault(string value)
    {
        Func<Task> act = () => WriteAsync(Parse(value), _options);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*'Value', row 2*WriteHighPrecisionNumbersAsText*");
    }

    [Theory]
    [MemberData(nameof(LongsBeyondLimit))]
    public async Task CreateExcelFileAsync_LongBeyondLimit_ThrowsByDefault(long value)
    {
        Func<Task> act = () => WriteAsync(value, _options);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*'Value', row 2*WriteHighPrecisionNumbersAsText*");
    }

    [Fact]
    public async Task GetExcelWorksheetAsync_WholeNumberWhose15DigitsAreAnotherDouble_GivesItUnchanged()
    {
        // 2^60 is exact as a double, and its 15 digit form 1152921504606850000 is a different one
        const long value = 1L << 60;

        // Written with SpreadCheetah, which keeps the digits that tell the two apart: ClosedXML writes only 15
        using MemoryStream workbook = new();
        await using (Spreadsheet spreadsheet = await Spreadsheet.CreateNewAsync(workbook))
        {
            await spreadsheet.StartWorksheetAsync("Report");
            await spreadsheet.AddRowAsync([new Cell("Value")]);
            await spreadsheet.AddRowAsync([new Cell(value)]);
            await spreadsheet.FinishAsync();
        }

        workbook.Position = 0;
        NumberRow<long>[] read = await new ExcelReader().GetExcelWorksheetAsync<NumberRow<long>>(workbook);

        read.Should().ContainSingle().Which.Value.Should().Be(value);
    }

    [Fact]
    public async Task CreateExcelFileAsync_NumberWrittenAsText_FitsTheColumnToAllItsDigits()
    {
        ExcelWriterOptions options = _options with { WriteHighPrecisionNumbersAsText = true, ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) };

        using MemoryStream number = await WriteAsync(1m / 3m, options);
        using MemoryStream text = await WriteAsync((1m / 3m).ToString(CultureInfo.InvariantCulture), options);
        using XLWorkbook writtenNumber = new(number);
        using XLWorkbook writtenText = new(text);

        writtenNumber.Worksheet(1).Column(1).Width.Should().Be(writtenText.Worksheet(1).Column(1).Width);
    }
}
