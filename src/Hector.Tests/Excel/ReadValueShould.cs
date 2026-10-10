using FluentAssertions;
using OfficeOpenXml;
using Hector.Excel;

#nullable disable

namespace Hector.Tests.Excel
{
    public class ReadValueShould
    {
        static ReadValueShould()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        }

        public enum Colour
        {
            Red,
            Green
        }

        public class ReadValueRow<T>
        {
            public int Id { get; set; }
            public T Value { get; set; }
        }

        // The Id column keeps the row from looking blank when the value cell is null.
        static async Task<T> ReadCell<T>(object cell)
        {
            using MemoryStream workbook = new();
            using (ExcelPackage package = new())
            {
                ExcelWorksheet sheet = package.Workbook.Worksheets.Add("Sheet1");
                sheet.Cells[1, 1].Value = "Id";
                sheet.Cells[1, 2].Value = "Value";
                sheet.Cells[2, 1].Value = 1;
                sheet.Cells[2, 2].Value = cell;
                package.SaveAs(workbook);
            }

            workbook.Position = 0;
            ReadValueRow<T>[] rows = await new ExcelReader().GetExcelWorksheetAsync<ReadValueRow<T>>(workbook);
            return rows.Single().Value;
        }

        // Null cells (IsDBNull branch)

        [Fact]
        public async Task ReadANullCellAsTheDefaultOfANonNullableValueType()
        {
            // Arrange
            object cell = null;

            // Act
            int value = await ReadCell<int>(cell);

            // Assert
            value.Should().Be(0);
        }

        [Fact]
        public async Task ReadANullCellAsNullForNullableAndReferenceTypes()
        {
            // Arrange & Act
            int? nullableInt = await ReadCell<int?>(null);
            string text = await ReadCell<string>(null);
            DateTime? nullableDate = await ReadCell<DateTime?>(null);

            // Assert
            nullableInt.Should().BeNull();
            text.Should().BeNull();
            nullableDate.Should().BeNull();
        }

        // Numeric and text cells into int

        [Theory]
        [InlineData(42.0, 42)]
        [InlineData("42", 42)]
        [InlineData("abc", 0)]
        public async Task ReadAnIntValueFromNumericOrTextCellsAndDefaultWhenUnparseable(object cell, int expected)
        {
            // Arrange & Act
            int value = await ReadCell<int>(cell);

            // Assert
            value.Should().Be(expected);
        }

        [Theory]
        [InlineData(42.0, 42)]
        [InlineData("42", 42)]
        [InlineData("abc", null)]
        public async Task ReadANullableIntValueFromNumericOrTextCellsAndNullWhenUnparseable(object cell, object expected)
        {
            // Arrange & Act
            int? value = await ReadCell<int?>(cell);

            // Assert
            value.Should().Be((int?)expected);
        }

        // Decimal, bool and string

        [Theory]
        [InlineData(12.5, 12.5)]
        [InlineData("12.5", 12.5)]
        [InlineData("abc", 0.0)]
        public async Task ReadADecimalValueFromNumericOrTextCellsAndDefaultWhenUnparseable(object cell, double expected)
        {
            // Arrange & Act
            decimal value = await ReadCell<decimal>(cell);

            // Assert
            value.Should().Be((decimal)expected);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData("true", true)]
        [InlineData("nope", false)]
        public async Task ReadABoolValueFromBooleanOrTextCellsAndDefaultWhenUnparseable(object cell, bool expected)
        {
            // Arrange & Act
            bool value = await ReadCell<bool>(cell);

            // Assert
            value.Should().Be(expected);
        }

        [Theory]
        [InlineData("abc", "abc")]
        [InlineData(42.0, "42")]
        public async Task ReadAStringValueFromAnyCellKind(object cell, string expected)
        {
            // Arrange & Act
            string value = await ReadCell<string>(cell);

            // Assert
            value.Should().Be(expected);
        }

        // Guid

        [Theory]
        [InlineData("3f2504e0-4f89-11d3-9a0c-0305e82c3301", "3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
        [InlineData("not-a-guid", "00000000-0000-0000-0000-000000000000")]
        public async Task ReadAGuidValueFromTextAndDefaultWhenUnparseable(object cell, string expected)
        {
            // Arrange & Act
            Guid value = await ReadCell<Guid>(cell);

            // Assert
            value.Should().Be(Guid.Parse(expected));
        }

        [Theory]
        [InlineData("3f2504e0-4f89-11d3-9a0c-0305e82c3301", "3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
        [InlineData("not-a-guid", null)]
        public async Task ReadANullableGuidValueFromTextAndNullWhenUnparseable(object cell, string expected)
        {
            // Arrange & Act
            Guid? value = await ReadCell<Guid?>(cell);

            // Assert
            value.Should().Be(expected is null ? null : Guid.Parse(expected));
        }

        // TimeSpan

        [Theory]
        [InlineData("01:30:00", 1.5)]
        [InlineData("not-a-timespan", 0.0)]
        public async Task ReadATimeSpanValueFromTextAndDefaultWhenUnparseable(object cell, double expectedHours)
        {
            // Arrange & Act
            TimeSpan value = await ReadCell<TimeSpan>(cell);

            // Assert
            value.Should().Be(TimeSpan.FromHours(expectedHours));
        }

        [Theory]
        [InlineData("01:30:00", 1.5)]
        [InlineData("not-a-timespan", null)]
        public async Task ReadANullableTimeSpanValueFromTextAndNullWhenUnparseable(object cell, object expectedHours)
        {
            // Arrange & Act
            TimeSpan? value = await ReadCell<TimeSpan?>(cell);

            // Assert
            value.Should().Be(expectedHours is null ? null : TimeSpan.FromHours((double)expectedHours));
        }

        // DateTimeOffset

        [Theory]
        [InlineData("2026-01-10T10:00:00+01:00", "2026-01-10T10:00:00+01:00")]
        [InlineData("not-a-date", null)]
        public async Task ReadADateTimeOffsetValueFromTextAndDefaultWhenUnparseable(object cell, string expected)
        {
            // Arrange & Act
            DateTimeOffset value = await ReadCell<DateTimeOffset>(cell);

            // Assert
            value.Should().Be(expected is null ? default : DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
        }

        [Theory]
        [InlineData("2026-01-10T10:00:00+01:00", "2026-01-10T10:00:00+01:00")]
        [InlineData("not-a-date", null)]
        public async Task ReadANullableDateTimeOffsetValueFromTextAndNullWhenUnparseable(object cell, string expected)
        {
            // Arrange & Act
            DateTimeOffset? value = await ReadCell<DateTimeOffset?>(cell);

            // Assert
            value.Should().Be(expected is null ? null : DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
        }

        // Enum

        [Theory]
        [InlineData("Green", Colour.Green)]
        [InlineData("Red", Colour.Red)]
        public async Task ReadAnEnumValueFromItsName(object cell, Colour expected)
        {
            // Arrange & Act
            Colour value = await ReadCell<Colour>(cell);

            // Assert
            value.Should().Be(expected);
        }

        [Fact]
        public async Task ReadAnEnumNullableAsNullWhenTheCellIsNull()
        {
            // Arrange & Act
            Colour? value = await ReadCell<Colour?>(null);

            // Assert
            value.Should().BeNull();
        }

        [Fact]
        public async Task ReadAnEnumNullableFromItsName()
        {
            // Arrange & Act
            Colour? value = await ReadCell<Colour?>("Green");

            // Assert
            value.Should().Be(Colour.Green);
        }

        // DateTime and DateTime?: numeric serials, text serials, and text dates

        [Theory]
        [InlineData(46096.0)]
        [InlineData("46096")]
        [InlineData("46096.5")]
        public async Task ReadADateSerialAsTheSameDateForDateTimeAndNullableDateTime(object cell)
        {
            // Arrange
            double serial = cell is string text ? double.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : (double)cell;
            DateTime expected = DateTime.FromOADate(serial);

            // Act
            DateTime value = await ReadCell<DateTime>(cell);
            DateTime? nullableValue = await ReadCell<DateTime?>(cell);

            // Assert
            value.Should().Be(expected);
            nullableValue.Should().Be(expected);
        }

        [Theory]
        [InlineData("2026-01-10")]
        public async Task ReadAnIsoDateTextAsTheSameDateForDateTimeAndNullableDateTime(object cell)
        {
            // Arrange
            DateTime expected = new(2026, 1, 10);

            // Act
            DateTime value = await ReadCell<DateTime>(cell);
            DateTime? nullableValue = await ReadCell<DateTime?>(cell);

            // Assert
            value.Should().Be(expected);
            nullableValue.Should().Be(expected);
        }

        [Theory]
        [InlineData("not-a-date")]
        [InlineData("1e10")]
        [InlineData("-657435")]
        [InlineData("2958466")]
        public async Task ReadAnUnparseableDateTextAsDefaultForDateTimeAndNullForNullableDateTime(object cell)
        {
            // Arrange & Act
            DateTime value = await ReadCell<DateTime>(cell);
            DateTime? nullableValue = await ReadCell<DateTime?>(cell);

            // Assert
            value.Should().Be(default(DateTime));
            nullableValue.Should().BeNull();
        }
    }
}
