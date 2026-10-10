using System.IO.Compression;
using System.Text;
using FluentAssertions;
using OfficeOpenXml;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelColsXmlRewriterShould
    {
        static ExcelColsXmlRewriterShould()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        }

        const string WorksheetEntryName = "xl/worksheets/sheet1.xml";

        public static IEnumerable<object[]> MarkerAtEveryOffsetAroundTheWindowBoundary()
        {
            foreach (int bufferSize in new[] { 1, 4, 10, 11 })
            {
                for (int prefixLength = 0; prefixLength <= 12; ++prefixLength)
                {
                    yield return new object[] { bufferSize, prefixLength };
                }
            }
        }

        public static IEnumerable<object[]> EveryAutoFitMode() =>
            Enum.GetValues(typeof(AutoFitMode)).Cast<object>().Select(mode => new object[] { mode });

        [Theory]
        [MemberData(nameof(MarkerAtEveryOffsetAroundTheWindowBoundary))]
        public async Task SpliceColsBeforeSheetDataWhereverTheMarkerFallsRelativeToTheReadWindow(int bufferSize, int prefixLength)
        {
            // Arrange
            // Multibyte prefix so the marker's byte offset is not a simple function of the character count.
            string prefix = new('ö', prefixLength);
            byte[] worksheet = Encoding.UTF8.GetBytes(prefix + "<sheetData><row r=\"1\"/></sheetData></worksheet>");
            byte[] expected = Encoding.UTF8.GetBytes(prefix + "<cols><col min=\"1\" max=\"1\" width=\"12\" customWidth=\"1\"/></cols>" + "<sheetData><row r=\"1\"/></sheetData></worksheet>");
            using MemoryStream source = BuildWorkbook(worksheet);
            using MemoryStream destination = new();

            // Act
            await ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(source, destination, [12], bufferSize, CancellationToken.None);

            // Assert
            ReadEntry(destination, WorksheetEntryName).Should().Equal(expected);
        }

        [Theory]
        [MemberData(nameof(EveryAutoFitMode))]
        public async Task WriteAnEmptyWorksheetWithoutFailingInAnyAutoFitMode(AutoFitMode mode)
        {
            // Arrange
            ExcelWriter writer = new(new ExcelWriterOptions("REMIRA Italia SRL", "Excel report") with
            {
                CreateHeaderRow = false,
                ColumnWidths = new ColumnWidthOptions(Mode: mode)
            });
            using MemoryStream output = new();

            // Act
            Func<Task> write = () => writer.CreateExcelFileAsync("Report", Array.Empty<ReportRow>(), output);

            // Assert
            await write.Should().NotThrowAsync(because: "an empty dataset is a valid export in every mode");
            using ExcelPackage package = new(new MemoryStream(output.ToArray()));
            package.Workbook.Worksheets.Should().ContainSingle();
        }

        static MemoryStream BuildWorkbook(byte[] worksheet)
        {
            MemoryStream stream = new();
            using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                using Stream entry = archive.CreateEntry(WorksheetEntryName).Open();
                entry.Write(worksheet, 0, worksheet.Length);
            }

            stream.Position = 0;
            return stream;
        }

        static byte[] ReadEntry(MemoryStream zip, string name)
        {
            using ZipArchive archive = new(new MemoryStream(zip.ToArray()), ZipArchiveMode.Read);
            using Stream entry = archive.GetEntry(name)!.Open();
            using MemoryStream content = new();
            entry.CopyTo(content);
            return content.ToArray();
        }
    }
}
