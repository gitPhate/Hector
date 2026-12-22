using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelWriterNullArgumentsShould
{
    static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

    static readonly ReportRow[] _rows = [new() { Member = "anna.rossi" }];
    static readonly string[] _columnNames = ["Member"];

    static IAsyncEnumerable<object?[]> UntypedRows() => new[] { new object?[] { "anna.rossi" } }.ToAsyncEnumerable();

    public static TheoryData<string, string> EveryWriterParameter() => new()
    {
        { "Array", "sheetName" },
        { "Array", "data" },
        { "Array", "stream" },
        { "Stream", "sheetName" },
        { "Stream", "data" },
        { "Stream", "stream" },
        { "DataTable", "sheetName" },
        { "DataTable", "data" },
        { "DataTable", "stream" },
        { "Untyped", "sheetName" },
        { "Untyped", "columnNames" },
        { "Untyped", "rows" },
        { "Untyped", "stream" },
        { "Sheets", "sheets" },
        { "Sheets", "stream" }
    };

    [Theory]
    [MemberData(nameof(EveryWriterParameter))]
    public async Task CreateExcelFileAsync_NullArgument_ThrowsNamingItBeforeWriting(string overload, string parameter)
    {
        // Arrange
        ExcelWriter writer = new(_options);
        using MemoryStream output = new();
        string sheetName = parameter == "sheetName" ? null! : "Report";
        Stream destination = parameter == "stream" ? null! : output;
        bool isData = parameter == "data";

        // Act
        Func<Task> writing = overload switch
        {
            "Array" => () => writer.CreateExcelFileAsync(sheetName, isData ? null! : _rows, destination),
            "Stream" => () => writer.CreateExcelFileAsync(sheetName, isData ? (IAsyncEnumerable<ReportRow>)null! : _rows.ToAsyncEnumerable(), destination),
            "DataTable" => () => writer.CreateExcelFileAsync(sheetName, isData ? (DataTable)null! : new DataTable(), destination),
            "Untyped" => () => writer.CreateExcelFileAsync(sheetName, parameter == "columnNames" ? null! : _columnNames, parameter == "rows" ? null! : UntypedRows(), destination),
            _ => () => writer.CreateExcelFileAsync(parameter == "sheets" ? null! : [new ExcelArraySheet<ReportRow>("Report", _rows)], destination)
        };

        // Assert
        (await writing.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be(parameter);
        output.Length.Should().Be(0);
    }

    public static TheoryData<string, string> EverySheetParameter() => new()
    {
        { "Array", "name" },
        { "Array", "data" },
        { "Stream", "name" },
        { "Stream", "data" },
        { "DataTable", "name" },
        { "DataTable", "data" },
        { "Untyped", "name" },
        { "Untyped", "columnNames" },
        { "Untyped", "rows" }
    };

    [Theory]
    [MemberData(nameof(EverySheetParameter))]
    public void SheetConstructor_NullArgument_ThrowsNamingIt(string sheet, string parameter)
    {
        // Arrange
        string name = parameter == "name" ? null! : "Report";
        bool isData = parameter == "data";

        // Act
        Func<ExcelSheet> creating = sheet switch
        {
            "Array" => () => new ExcelArraySheet<ReportRow>(name, isData ? null! : _rows),
            "Stream" => () => new ExcelAsyncSheet<ReportRow>(name, isData ? null! : _rows.ToAsyncEnumerable()),
            "DataTable" => () => new ExcelDataTableSheet(name, isData ? null! : new DataTable()),
            _ => () => new ExcelAsyncSheet(name, parameter == "columnNames" ? null! : _columnNames, parameter == "rows" ? null! : UntypedRows())
        };

        // Assert
        creating.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be(parameter);
    }

    [Fact]
    public void Constructor_NullOptions_Throws()
    {
        // Act
        Func<ExcelWriter> creating = () => new ExcelWriter(null!);

        // Assert
        creating.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("options");
    }
}
