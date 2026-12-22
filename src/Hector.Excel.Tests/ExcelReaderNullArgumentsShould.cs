using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Excel.Tests;

public class ExcelReaderNullArgumentsShould
{
    static readonly ExcelReader _reader = new();

    public static TheoryData<string, string> EveryParameter() => new()
    {
        { "GetExcelWorksheet", "filePath" },
        { "EnumerateExcelWorksheet", "filePath" },
        { "GetExcelWorksheetAsync", "fileStream" },
        { "EnumerateExcelWorksheetAsync", "fileStream" },
        { "GetSheetNamesByPath", "filePath" },
        { "GetSheetNamesByStream", "fileStream" }
    };

    // The Enumerate methods are not enumerated here: they have to fail at the call
    [Theory]
    [MemberData(nameof(EveryParameter))]
    public async Task Read_NullSource_ThrowsNamingItAtTheCall(string method, string parameter)
    {
        // Act
        Func<Task> reading = method switch
        {
            "GetExcelWorksheet" => () => Task.FromResult(_reader.GetExcelWorksheet<ReportRow>(null!)),
            "EnumerateExcelWorksheet" => () => Task.FromResult(_reader.EnumerateExcelWorksheet<ReportRow>(null!)),
            "GetExcelWorksheetAsync" => () => _reader.GetExcelWorksheetAsync<ReportRow>(null!).AsTask(),
            "EnumerateExcelWorksheetAsync" => () => Task.FromResult(_reader.EnumerateExcelWorksheetAsync<ReportRow>(null!)),
            "GetSheetNamesByPath" => () => Task.FromResult(ExcelReader.GetSheetNames((string)null!)),
            _ => () => Task.FromResult(ExcelReader.GetSheetNames((Stream)null!))
        };

        // Assert
        (await reading.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be(parameter);
    }
}
