using System;
using System.Collections.Generic;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelWriterColumnWidthValidationShould
{
    static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

    static Dictionary<string, double> Width(double width) => new() { ["Fine"] = 10, ["Broken"] = width };

    public static TheoryData<ColumnWidthOptions, string> BrokenRules() => new()
    {
        { new ColumnWidthOptions(MinWidth: -1), "MinWidth" },
        { new ColumnWidthOptions(MinWidth: 256, MaxWidth: 256), "MinWidth" },
        { new ColumnWidthOptions(MinWidth: double.NaN), "MinWidth" },
        { new ColumnWidthOptions(MinWidth: 30, MaxWidth: 20), "MinWidth" },
        { new ColumnWidthOptions(MinWidth: 0, MaxWidth: 256), "MaxWidth" },
        { new ColumnWidthOptions(MaxWidth: double.NaN), "MaxWidth" },
        { new ColumnWidthOptions(Padding: -0.1), "Padding" },
        { new ColumnWidthOptions(Padding: double.NaN), "Padding" },
        { new ColumnWidthOptions(Padding: double.PositiveInfinity), "Padding" },
        { new ColumnWidthOptions(SampleRows: 0), "SampleRows" },
        { new ColumnWidthOptions(SampleRows: -1), "SampleRows" },
        { new ColumnWidthOptions(ColumnWidths: Width(-5)), "ColumnWidths" },
        { new ColumnWidthOptions(ColumnWidths: Width(255.5)), "ColumnWidths" },
        { new ColumnWidthOptions(ColumnWidths: Width(double.NaN)), "ColumnWidths" }
    };

    [Theory]
    [MemberData(nameof(BrokenRules))]
    public void Constructor_InvalidColumnWidthOption_ThrowsNamingIt(ColumnWidthOptions columnWidths, string option)
    {
        // Act
        Func<ExcelWriter> creating = () => new ExcelWriter(_options with { ColumnWidths = columnWidths });

        // Assert
        creating.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be(option);
    }

    public static TheoryData<ColumnWidthOptions> Bounds() =>
    [
        new ColumnWidthOptions(MinWidth: 0, MaxWidth: 0),
        new ColumnWidthOptions(MinWidth: 255, MaxWidth: 255),
        new ColumnWidthOptions(Padding: 0),
        new ColumnWidthOptions(SampleRows: 1),
        new ColumnWidthOptions(ColumnWidths: new Dictionary<string, double> { ["Narrow"] = 0, ["Wide"] = 255 })
    ];

    [Theory]
    [MemberData(nameof(Bounds))]
    public void Constructor_ColumnWidthOptionAtItsBound_IsAccepted(ColumnWidthOptions columnWidths)
    {
        // Act
        Func<ExcelWriter> creating = () => new ExcelWriter(_options with { ColumnWidths = columnWidths });

        // Assert
        creating.Should().NotThrow();
    }
}
