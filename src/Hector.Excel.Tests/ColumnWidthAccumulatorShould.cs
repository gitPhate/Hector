using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests
{
    public class ColumnWidthAccumulatorShould
    {
        // No clamping and no padding, so the resolved width is the raw measured width
        static readonly ColumnWidthOptions _rawWidths = new(MinWidth: 0, MaxWidth: 1000, Padding: 0);

        static double WidthOfValue(object? value, string? numberFormat = null)
        {
            ColumnWidthAccumulator accumulator = new(1, _rawWidths);
            accumulator.Observe(0, value, numberFormat, bold: false);
            return accumulator.ResolveWidths(["Column"])[0];
        }

        static double WidthOfHeader(string text, bool bold)
        {
            ColumnWidthAccumulator accumulator = new(1, _rawWidths);
            accumulator.ObserveHeader(0, text, bold);
            return accumulator.ResolveWidths([text])[0];
        }

        [Fact]
        public void ObserveHeader_BoldHeader_MeasuresWiderThanNonBold()
        {
            // Act
            double bold = WidthOfHeader("Customer return reason", bold: true);
            double regular = WidthOfHeader("Customer return reason", bold: false);

            // Assert
            bold.Should().BeGreaterThan(regular);
        }

        [Fact]
        public void Observe_DoubleValue_MeasuresLikeExcelGeneralFormat()
        {
            // Act
            double width = WidthOfValue(0.1 + 0.2);

            // Assert
            width.Should().Be(WidthOfValue("0.3"));
        }

        [Theory]
        [InlineData(true, "TRUE")]
        [InlineData(false, "FALSE")]
        public void Observe_BooleanValue_MeasuresAsExcelDisplaysIt(bool value, string displayed)
        {
            // Act
            double width = WidthOfValue(value);

            // Assert
            width.Should().Be(WidthOfValue(displayed));
        }
    }
}
