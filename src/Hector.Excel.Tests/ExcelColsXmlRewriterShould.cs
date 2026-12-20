using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests
{
    public class ExcelColsXmlRewriterShould
    {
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
        public async Task RezipWithColumnWidthsAsync_MarkerAtAnyReadWindowOffset_SplicesColsBeforeSheetData(int bufferSize, int prefixLength)
        {
            // Arrange
            // Multibyte prefix so the marker's byte offset is not a simple function of the character count.
            string prefix = new('ö', prefixLength);
            byte[] worksheet = Encoding.UTF8.GetBytes(prefix + "<sheetData><row r=\"1\"/></sheetData></worksheet>");
            byte[] expected = Encoding.UTF8.GetBytes(prefix + "<cols><col min=\"1\" max=\"1\" width=\"12\" customWidth=\"1\"/></cols>" + "<sheetData><row r=\"1\"/></sheetData></worksheet>");
            using MemoryStream source = BuildWorkbook(worksheet);
            using MemoryStream destination = new();

            // Act
            await ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(source, destination, [[12]], bufferSize, CancellationToken.None);

            // Assert
            ReadEntry(destination, WorksheetEntryName).Should().Equal(expected);
        }

        [Fact]
        public async Task RezipWithColumnWidthsAsync_SomeSheetsWithoutWidths_PatchesOnlyThoseWithWidths()
        {
            // Arrange
            byte[] first = Encoding.UTF8.GetBytes("<sheetData/>");
            byte[] second = Encoding.UTF8.GetBytes("<sheetData><row r=\"1\"/></sheetData>");
            byte[] third = Encoding.UTF8.GetBytes("<sheetData/>");
            using MemoryStream source = BuildWorkbook(("xl/worksheets/sheet1.xml", first), ("xl/worksheets/sheet2.xml", second), ("xl/worksheets/sheet3.xml", third));
            using MemoryStream destination = new();

            // Act
            await ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(source, destination, [null, [20], [5, 6]], CancellationToken.None);

            // Assert
            ReadEntry(destination, "xl/worksheets/sheet1.xml").Should().Equal(first);
            ReadEntry(destination, "xl/worksheets/sheet2.xml").Should().Equal(Encoding.UTF8.GetBytes("<cols><col min=\"1\" max=\"1\" width=\"20\" customWidth=\"1\"/></cols><sheetData><row r=\"1\"/></sheetData>"));
            ReadEntry(destination, "xl/worksheets/sheet3.xml").Should().Equal(Encoding.UTF8.GetBytes("<cols><col min=\"1\" max=\"1\" width=\"5\" customWidth=\"1\"/><col min=\"2\" max=\"2\" width=\"6\" customWidth=\"1\"/></cols><sheetData/>"));
        }

        [Fact]
        public async Task RezipWithColumnWidthsAsync_MissingWorksheet_Throws()
        {
            // Arrange
            using MemoryStream source = BuildWorkbook(("xl/worksheets/sheet1.xml", Encoding.UTF8.GetBytes("<sheetData/>")));
            using MemoryStream destination = new();

            // Act
            Func<Task> rezip = () => ExcelColsXmlRewriter.RezipWithColumnWidthsAsync(source, destination, [null, [20]], CancellationToken.None);

            // Assert
            await rezip.Should().ThrowAsync<InvalidOperationException>().WithMessage("*sheet2.xml*");
        }

        [Theory]
        [MemberData(nameof(EveryAutoFitMode))]
        public async Task RezipWithColumnWidthsAsync_EmptyWorksheet_WritesInAnyAutoFitMode(AutoFitMode mode)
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
            using XLWorkbook package = new(new MemoryStream(output.ToArray()));
            package.Worksheets.Should().ContainSingle();
        }

        static MemoryStream BuildWorkbook(byte[] worksheet) => BuildWorkbook((WorksheetEntryName, worksheet));

        static MemoryStream BuildWorkbook(params (string Name, byte[] Content)[] worksheets)
        {
            MemoryStream stream = new();
            using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach ((string name, byte[] content) in worksheets)
                {
                    using Stream entry = archive.CreateEntry(name).Open();
                    entry.Write(content, 0, content.Length);
                }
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
