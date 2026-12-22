using Hector.Testing;
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class ExcelIntegrationTests : IDisposable
    {
        // Set in a .env file (see .env.example) to keep the written workbooks there for a manual look
        const string KeepSamplesDirectoryVariable = "HECTOR_EXCEL_SAMPLES_DIR";

        static readonly ExcelWriterOptions _options = new("REMIRA Italia SRL", "Excel report");

        static ExcelIntegrationTests()
        {
            DotNetEnv.Env.TraversePath().Load();
        }

        readonly string _directory;
        readonly bool _keepFiles;

        public ExcelIntegrationTests()
        {
            string? keepDirectory = Environment.GetEnvironmentVariable(KeepSamplesDirectoryVariable);
            _keepFiles = !string.IsNullOrWhiteSpace(keepDirectory);
            _directory = _keepFiles ? keepDirectory! : Path.Combine(Path.GetTempPath(), "sisifo-excel-" + Path.GetRandomFileName());
            Directory.CreateDirectory(_directory);
        }

        public void Dispose()
        {
            if (!_keepFiles)
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [Fact]
        public async Task CreateExcelFileAsync_EveryMappedType_RoundTripsThroughReader()
        {
            // Arrange
            AllTypesRow[] rows =
            [
                new()
                {
                    Text = "Reso cliente",
                    IntValue = -42,
                    LongValue = 9_000_000_000L,
                    ShortValue = 123,
                    ByteValue = 200,
                    SByteValue = -100,
                    UIntValue = 123_456u,
                    ULongValue = 987_654_321UL,
                    DoubleValue = 3.25,
                    DecimalValue = 12.5m,
                    BoolValue = true,
                    DateValue = new DateTime(2026, 3, 15),
                    Status = ReportStatus.Approved,
                    Identifier = Guid.NewGuid(),
                    Duration = TimeSpan.FromMinutes(90),
                    Offset = new DateTimeOffset(2026, 3, 15, 10, 30, 0, TimeSpan.FromHours(1)),
                    Initial = 'R',
                    Note = null
                }
            ];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);
            AllTypesRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<AllTypesRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }

        [Fact]
        public async Task CreateExcelFileAsync_AttributedType_ReadsBackThroughReader()
        {
            // Arrange
            AttributedRoundTripRow[] rows = [new() { Id = 7, Code = "R01", Note = "kept" }];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);
            AttributedRoundTripRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<AttributedRoundTripRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }

        [Fact]
        public async Task CreateExcelFileAsync_DateOnlyAndTimeOnly_ReadsBackThroughReader()
        {
            // Arrange
            DateAndTimeRow[] rows =
            [
                new() { Day = new DateOnly(2026, 3, 15), Time = new TimeOnly(10, 30, 15), OptionalDay = new DateOnly(2026, 12, 31), OptionalTime = new TimeOnly(23, 59, 59) },
                new() { Day = new DateOnly(1999, 1, 2), Time = new TimeOnly(0, 0, 0), OptionalDay = null, OptionalTime = null }
            ];
            ExcelWriter writer = new(_options);
            using MemoryStream output = new();

            // Act
            await writer.CreateExcelFileAsync("Report", rows, output);
            DateAndTimeRow[] readBack = await new ExcelReader().GetExcelWorksheetAsync<DateAndTimeRow>(new MemoryStream(output.ToArray()));

            // Assert
            readBack.Should().BeEquivalentTo(rows);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CreateExcelFileAsync_AsyncSourceExactMode_EnumeratesExactlyOnce(bool untyped)
        {
            // Arrange: AutoFitMode.Exact needs a temp-file write pass to measure widths before the re-zip pass -
            // if it ever re-enumerated the data source for that, this single-use sequence would throw the second time
            ReportRow[] rows = [new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), Hours = 7.5m, Note = "Development" }];
            SingleUseAsyncEnumerable<ReportRow> source = new(rows);
            SingleUseAsyncEnumerable<object?[]> untypedSource = new(rows.Select(r => new object?[] { r.Member, r.Date, r.Hours, r.Note }).ToArray());
            ExcelWriterOptions options = _options with { ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact) };
            ExcelWriter writer = new(options);
            using MemoryStream output = new();

            // Act
            Func<Task> writing = untyped
                ? () => writer.CreateExcelFileAsync("Report", ["Member", "Date", "Hours", "Note"], untypedSource, output)
                : () => writer.CreateExcelFileAsync("Report", source, output);

            // Assert
            await writing.Should().NotThrowAsync();
        }

        [Theory]
        [InlineData(AutoFitMode.None, false)]
        [InlineData(AutoFitMode.None, true)]
        [InlineData(AutoFitMode.Sample, false)]
        [InlineData(AutoFitMode.Sample, true)]
        [InlineData(AutoFitMode.Exact, false)]
        [InlineData(AutoFitMode.Exact, true)]
        public async Task CreateExcelFileAsync_OneMillionRows_KeepsPeakLiveMemoryFlat(AutoFitMode mode, bool untyped)
        {
            // Arrange
            const int RowCount = 1_000_000;
            const long GenerousCapBytes = 32 * 1024 * 1024;
            string tempFilePath = Path.GetTempFileName();

            try
            {
                ExcelWriter writer = new(_options with { ColumnWidths = new ColumnWidthOptions(Mode: mode) });

                // Act
                long peakRetainedBytes = await MeasurePeakRetainedBytesAsync(async () =>
                {
                    using FileStream stream = new(tempFilePath, FileMode.Create, FileAccess.Write);
                    if (untyped)
                    {
                        IAsyncEnumerable<object?[]> untypedRows = GenerateMemoryRows(RowCount).Select(r => new object?[] { r.Id, r.Name, r.Amount, r.When }).ToAsyncEnumerable();
                        await writer.CreateExcelFileAsync("Report", ["Id", "Name", "Amount", "When"], untypedRows, stream);
                    }
                    else
                    {
                        await writer.CreateExcelFileAsync("Report", GenerateMemoryRows(RowCount).ToAsyncEnumerable(), stream);
                    }
                });

                // Assert: streaming peaks around 0.5 MB, while buffering the whole 1,000,000-row sequence peaks around
                // 110 MB, so the 32 MB cap separates the two with room on both sides
                peakRetainedBytes.Should().BeLessThan(GenerousCapBytes, because: $"AutoFitMode.{mode} must stream rows rather than buffering all 1,000,000 of them");
            }
            finally
            {
                File.Delete(tempFilePath);
            }
        }

        [Fact]
        public async Task CreateExcelFileAsync_TypedArray_WritesFullyStyledReport()
        {
            // Arrange
            Guid identifier = Guid.NewGuid();
            DateTimeOffset offset = new(2026, 3, 15, 10, 30, 0, TimeSpan.FromHours(1));
            FullReportRow[] rows =
            [
                new()
                {
                    Text = "Reso cliente", Int = -42, Long = 9_000_000_000L, Short = 123, Byte = 200, SByte = -100, UInt = 123_456u, ULong = 987_654_321UL,
                    Float = 1.5f, Double = 3.25, Decimal = 1234.5m, Bool = true, Date = new DateTime(2026, 3, 15), OptionalDate = new DateTime(2026, 3, 18),
                    Status = ReportStatus.Approved, Id = identifier, Duration = TimeSpan.FromMinutes(90), Offset = offset, Initial = 'R',
                    Link = "https://www.remira.com/", Note = "Development"
                },
                new()
                {
                    Text = "Perché è già l'ora? <&> \"quote\" 😀", Date = new DateTime(2026, 3, 16), OptionalDate = null,
                    Link = "not a link", Note = "line one\nline two with a much longer text that should wrap inside the cell"
                },
                new() { Text = "Third", Date = new DateTime(2026, 3, 17), Link = "https://www.remira.com/support", Note = null }
            ];
            ExcelStyle headerStyle = new(BackgroundColor: ExcelColor.FromHex("#4F81BD"), FontColor: Color.White, Bold: true);
            ExcelWriterOptions options = _options with
            {
                Subject = "Full report",
                FormatIntegerValues = true,
                TypeFormatMap = new Dictionary<Type, string> { { typeof(DateTime), "dd/MM/yyyy" }, { typeof(long), "0" } },
                ColumnWidths = new ColumnWidthOptions(Mode: AutoFitMode.Exact),
                HeaderStyle = headerStyle,
                RowStyle = row => row switch
                {
                    2 => new ExcelStyle(Italic: true, WrapText: true, HorizontalAlignment: ExcelHorizontalAlignment.Center),
                    3 => new ExcelStyle(Underline: true, BackgroundColor: ExcelColor.FromHex("#DCE6F1"), HorizontalAlignment: ExcelHorizontalAlignment.Right),
                    4 => new ExcelStyle(Bold: true, FontColor: ExcelColor.FromHex("#C00000"), HorizontalAlignment: ExcelHorizontalAlignment.Left),
                    _ => null
                }
            };
            ExcelWriter writer = new(options);

            // Act
            string path = await WriteWorkbookAsync("full-report", stream => writer.CreateExcelFileAsync("Report", rows, stream));

            // Assert
            using XLWorkbook workbook = new(path);
            IXLWorksheet sheet = workbook.Worksheet(1);
            workbook.Properties.Author.Should().Be("REMIRA Italia SRL");
            workbook.Properties.Title.Should().Be("Excel report");
            workbook.Properties.Subject.Should().Be("Full report");

            int lastColumn = sheet.LastColumnUsed()!.ColumnNumber();
            sheet.LastRowUsed()!.RowNumber().Should().Be(4);
            sheet.AutoFilter.IsEnabled.Should().BeTrue();
            sheet.AutoFilter.Range.RangeAddress.ToStringRelative().Should().Be($"A1:{sheet.Cell(1, lastColumn).Address.ColumnLetter}1");
            At(sheet, 1, "Text").Style.Font.Bold.Should().BeTrue();
            At(sheet, 1, "Text").Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(headerStyle.BackgroundColor!.Value.ToArgb());
            At(sheet, 1, "Text").Style.Font.FontColor.Color.ToArgb().Should().Be(Color.White.ToArgb());

            At(sheet, 2, "Text").GetText().Should().Be("Reso cliente");
            At(sheet, 2, "Int").GetValue<int>().Should().Be(-42);
            At(sheet, 2, "Int").Style.NumberFormat.Format.Should().Be("#,##0");
            At(sheet, 2, "Long").GetValue<long>().Should().Be(9_000_000_000L);
            At(sheet, 2, "Long").Style.NumberFormat.Format.Should().Be("0", because: "the explicit long format wins over FormatIntegerValues");
            At(sheet, 2, "Short").GetValue<int>().Should().Be(123);
            At(sheet, 2, "Byte").GetValue<int>().Should().Be(200);
            At(sheet, 2, "SByte").GetValue<int>().Should().Be(-100);
            At(sheet, 2, "UInt").GetValue<long>().Should().Be(123_456);
            At(sheet, 2, "ULong").GetValue<decimal>().Should().Be(987_654_321m);
            At(sheet, 2, "Float").GetValue<double>().Should().Be(1.5);
            At(sheet, 2, "Double").GetValue<double>().Should().Be(3.25);
            At(sheet, 2, "Decimal").GetValue<decimal>().Should().Be(1234.5m);
            At(sheet, 2, "Decimal").Style.NumberFormat.Format.Should().Be("#,##0.00");
            At(sheet, 2, "Bool").GetValue<bool>().Should().BeTrue();
            At(sheet, 2, "Date").GetValue<DateTime>().Should().Be(new DateTime(2026, 3, 15));
            At(sheet, 2, "Date").Style.NumberFormat.Format.Should().Be("dd/MM/yyyy");
            At(sheet, 2, "OptionalDate").GetValue<DateTime>().Should().Be(new DateTime(2026, 3, 18));
            At(sheet, 2, "OptionalDate").Style.NumberFormat.Format.Should().Be("dd/MM/yyyy");
            At(sheet, 2, "Status").GetText().Should().Be("Approved");
            At(sheet, 2, "Id").GetText().Should().Be(identifier.ToString());
            At(sheet, 2, "Duration").GetText().Should().Be(TimeSpan.FromMinutes(90).ToString(null, CultureInfo.InvariantCulture));
            At(sheet, 2, "Offset").GetText().Should().Be(offset.ToString(null, CultureInfo.InvariantCulture));
            At(sheet, 2, "Initial").GetText().Should().Be("R");
            At(sheet, 2, "Link").FormulaA1.Should().Be("HYPERLINK(\"https://www.remira.com/\",\"https://www.remira.com/\")");
            At(sheet, 2, "Link").Style.Font.Underline.Should().Be(XLFontUnderlineValues.Single);
            At(sheet, 2, "Link").Style.Font.FontColor.Color.ToArgb().Should().Be(Color.Blue.ToArgb());

            At(sheet, 3, "Text").GetText().Should().Be("Perché è già l'ora? <&> \"quote\" 😀");
            At(sheet, 3, "OptionalDate").IsEmpty().Should().BeTrue();
            At(sheet, 3, "Link").FormulaA1.Should().BeEmpty();
            At(sheet, 3, "Link").GetText().Should().Be("not a link");
            At(sheet, 3, "Note").GetText().Replace("\r\n", "\n").Should().Be("line one\nline two with a much longer text that should wrap inside the cell");

            At(sheet, 2, "Text").Style.Font.Italic.Should().BeTrue();
            At(sheet, 2, "Text").Style.Alignment.WrapText.Should().BeTrue();
            At(sheet, 2, "Text").Style.Alignment.Horizontal.Should().Be(XLAlignmentHorizontalValues.Center);
            At(sheet, 3, "Text").Style.Font.Underline.Should().Be(XLFontUnderlineValues.Single);
            At(sheet, 3, "Text").Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(ExcelColor.FromHex("#DCE6F1").ToArgb());
            At(sheet, 3, "Text").Style.Alignment.Horizontal.Should().Be(XLAlignmentHorizontalValues.Right);
            At(sheet, 4, "Text").Style.Font.Bold.Should().BeTrue();
            At(sheet, 4, "Text").Style.Font.FontColor.Color.ToArgb().Should().Be(ExcelColor.FromHex("#C00000").ToArgb());
            At(sheet, 4, "Text").Style.Alignment.Horizontal.Should().Be(XLAlignmentHorizontalValues.Left);
            At(sheet, 4, "Link").FormulaA1.Should().NotBeEmpty();

            At(sheet, 2, "Day").Style.NumberFormat.Format.Should().Be("yyyy-MM-dd");
            At(sheet, 2, "Time").Style.NumberFormat.Format.Should().Be("HH:mm:ss");

            sheet.Column(HeaderColumn(sheet, "Note")).Width.Should().BeGreaterThan(sheet.Column(HeaderColumn(sheet, "Bool")).Width, because: "Exact widths follow each column's widest content");
            sheet.Column(HeaderColumn(sheet, "Note")).Width.Should().BeLessThanOrEqualTo(60);
        }

        [Fact]
        public async Task CreateExcelFileAsync_StreamedSourceExactWidths_WritesThroughTempFilePass()
        {
            // Arrange
            const int RowCount = 2_500;
            const int WideRowIndex = 2_000;
            ExcelWriterOptions options = StreamingOptions(AutoFitMode.Exact, sampleRows: 100);
            ExcelWriter writer = new(options);

            // Act
            string path = await WriteWorkbookAsync("streamed-exact", stream => writer.CreateExcelFileAsync("Streamed", GenerateStreamRows(RowCount, WideRowIndex).ToAsyncEnumerable(), stream));

            // Assert
            using XLWorkbook workbook = new(path);
            IXLWorksheet sheet = workbook.Worksheet(1);
            AssertStreamedSheet(sheet, RowCount);
            sheet.Column(HeaderColumn(sheet, "Note")).Width.Should().BeGreaterThanOrEqualTo(40, because: "Exact measures every row, including the wide one far past the first rows");
        }

        [Fact]
        public async Task CreateExcelFileAsync_SampledStreamedAndDataTableSheets_WritesOneWorkbook()
        {
            // Arrange
            const int RowCount = 2_500;
            const int WideRowIndex = 2_000;
            DataTable table = new();
            table.Columns.Add("Id", typeof(int));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Amount", typeof(decimal));
            table.Columns.Add("When", typeof(DateTime));
            table.Columns.Add("Flag", typeof(bool));
            table.Columns.Add("Mixed", typeof(object));
            table.Columns.Add("Optional", typeof(string));
            table.Columns.Add("Secret", typeof(string));
            table.Rows.Add(1, "Anna", 12.5m, new DateTime(2026, 3, 15), true, 7.5m, "present", "hidden");
            table.Rows.Add(2, "Bruno", 0m, new DateTime(2026, 3, 16), false, new DateTime(2026, 3, 16), DBNull.Value, "hidden");
            ExcelWriter writer = new(StreamingOptions(AutoFitMode.Sample, sampleRows: 100));
            ExcelSheet[] sheets =
            [
                new ExcelAsyncSheet<StreamRow>("Streamed", GenerateStreamRows(RowCount, WideRowIndex).ToAsyncEnumerable()),
                new ExcelDataTableSheet("Table", table, propertiesToExclude: ["Secret"])
            ];

            // Act
            string path = await WriteWorkbookAsync("sampled-streamed-and-table", stream => writer.CreateExcelFileAsync(sheets, stream));

            // Assert
            using XLWorkbook workbook = new(path);
            workbook.Worksheets.Select(w => w.Name).Should().Equal("Streamed", "Table");

            IXLWorksheet streamed = workbook.Worksheet("Streamed");
            AssertStreamedSheet(streamed, RowCount);
            streamed.Column(HeaderColumn(streamed, "Note")).Width.Should().BeLessThan(20, because: "Sample measures only the first 100 rows, so the late wide value does not widen the column");

            IXLWorksheet sheet = workbook.Worksheet("Table");
            string[] header = [.. sheet.Row(1).CellsUsed().Select(c => c.GetText())];
            header.Should().Equal("Id", "Name", "Amount", "When", "Flag", "Mixed", "Optional");
            sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue();
            sheet.AutoFilter.IsEnabled.Should().BeTrue();
            At(sheet, 2, "Id").GetValue<int>().Should().Be(1);
            At(sheet, 2, "Name").GetText().Should().Be("Anna");
            At(sheet, 2, "Amount").Style.NumberFormat.Format.Should().Be("#,##0.00");
            At(sheet, 2, "When").Style.NumberFormat.Format.Should().Be("yyyy-MM-dd");
            At(sheet, 2, "Flag").GetValue<bool>().Should().BeTrue();
            At(sheet, 2, "Mixed").Style.NumberFormat.Format.Should().Be("#,##0.00", because: "an object column is formatted by each value's runtime type");
            At(sheet, 3, "Mixed").Style.NumberFormat.Format.Should().Be("yyyy-MM-dd");
            At(sheet, 2, "Optional").GetText().Should().Be("present");
            At(sheet, 3, "Optional").IsEmpty().Should().BeTrue(because: "DBNull is an empty cell");
            sheet.LastRowUsed()!.RowNumber().Should().Be(3);
        }

        [Fact]
        public async Task CreateExcelFileAsync_NoHeader_StartsDataAtFirstRow()
        {
            // Arrange
            ExcelWriterOptions options = _options with
            {
                CreateHeaderRow = false,
                RowStyle = row => row == 1 ? new ExcelStyle(Bold: true, BackgroundColor: ExcelColor.FromHex("#FFCC00")) : null
            };
            ExcelWriter writer = new(options);
            ReportRow[] rows =
            [
                new() { Member = "anna.rossi", Date = new DateTime(2026, 3, 15), Hours = 7.5m, Note = "first" },
                new() { Member = "bruno.bianchi", Date = new DateTime(2026, 3, 16), Hours = 4m, Note = "second" }
            ];

            // Act
            string path = await WriteWorkbookAsync("no-header", stream => writer.CreateExcelFileAsync("Report", rows, stream));

            // Assert
            using XLWorkbook workbook = new(path);
            IXLWorksheet sheet = workbook.Worksheet(1);
            sheet.Cell(1, 1).GetText().Should().Be("anna.rossi");
            sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue(because: "RowStyle numbering starts at the first data row when there is no header");
            sheet.Cell(1, 1).Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(ExcelColor.FromHex("#FFCC00").ToArgb());
            sheet.Cell(2, 1).GetText().Should().Be("bruno.bianchi");
            sheet.Cell(2, 1).Style.Font.Bold.Should().BeFalse();
            sheet.LastRowUsed()!.RowNumber().Should().Be(2);
            sheet.AutoFilter.IsEnabled.Should().BeFalse(because: "there is no header row to filter");
        }

        [Fact]
        public async Task CreateExcelFileAsync_AttributedColumnsWidthsAndUrls_AppliesTogether()
        {
            // Arrange
            CatalogRow[] rows =
            [
                new() { Quantity = 3, Code = "R01", Website = "https://www.remira.com/", InternalNote = "hidden" },
                new() { Quantity = 10, Code = "R02", Website = "https://www.remira.com/support", InternalNote = "hidden" }
            ];
            ExcelWriterOptions options = _options with
            {
                DetectHyperlinks = false,
                AutoFilterHeader = false,
                ColumnWidths = new ColumnWidthOptions(
                    Mode: AutoFitMode.Explicit,
                    ColumnWidths: new Dictionary<string, double> { ["Codice"] = 30, ["Sito web"] = 45 })
            };
            ExcelWriter writer = new(options);

            // Act
            string path = await WriteWorkbookAsync("catalog", stream => writer.CreateExcelFileAsync("Catalog", rows, stream, propertiesToExclude: [nameof(CatalogRow.InternalNote)]));

            // Assert
            using XLWorkbook workbook = new(path);
            IXLWorksheet sheet = workbook.Worksheet(1);
            string[] header = [.. sheet.Row(1).CellsUsed().Select(c => c.GetText())];
            header.Should().Equal("Codice", "Sito web", "Quantity");
            At(sheet, 2, "Codice").GetText().Should().Be("R01");
            At(sheet, 2, "Sito web").GetText().Should().Be("https://www.remira.com/");
            At(sheet, 2, "Sito web").FormulaA1.Should().BeEmpty(because: "hyperlink detection is off");
            At(sheet, 3, "Quantity").GetValue<int>().Should().Be(10);
            sheet.Column(1).Width.Should().BeApproximately(30, 1);
            sheet.Column(2).Width.Should().BeApproximately(45, 1);
            sheet.Column(3).Width.Should().Be(sheet.ColumnWidth, because: "a column missing from the dictionary keeps the Excel default");
            sheet.AutoFilter.IsEnabled.Should().BeFalse();
        }

        static ExcelWriterOptions StreamingOptions(AutoFitMode mode, int sampleRows) =>
            _options with
            {
                ColumnWidths = new ColumnWidthOptions(Mode: mode, SampleRows: sampleRows),
                HeaderStyle = new ExcelStyle(Bold: true, BackgroundColor: ExcelColor.FromHex("#4F81BD"), FontColor: Color.White),
                RowStyle = row => row % 2 == 0 ? new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#DCE6F1")) : null
            };

        static IEnumerable<StreamRow> GenerateStreamRows(int count, int wideRowIndex)
        {
            DateTime baseDate = new(2026, 1, 1);

            for (int i = 0; i < count; ++i)
            {
                yield return new StreamRow
                {
                    Id = i,
                    Name = $"Row {i}",
                    Amount = i * 1.5m,
                    When = baseDate.AddDays(i % 365),
                    Note = i == wideRowIndex ? new string('w', 40) : "ok"
                };
            }
        }

        static void AssertStreamedSheet(IXLWorksheet sheet, int rowCount)
        {
            sheet.LastRowUsed()!.RowNumber().Should().Be(rowCount + 1);
            sheet.AutoFilter.IsEnabled.Should().BeTrue();
            sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue();
            At(sheet, 2, "Name").GetText().Should().Be("Row 0");
            At(sheet, rowCount + 1, "Name").GetText().Should().Be($"Row {rowCount - 1}");
            At(sheet, 2, "Amount").Style.NumberFormat.Format.Should().Be("#,##0.00");
            At(sheet, 2, "When").Style.NumberFormat.Format.Should().Be("yyyy-MM-dd");
            At(sheet, 2, "Name").Style.Fill.BackgroundColor.Color.ToArgb().Should().Be(ExcelColor.FromHex("#DCE6F1").ToArgb(), because: "row 2 is even");
            At(sheet, 3, "Name").Style.Fill.BackgroundColor.Color.ToArgb().Should().NotBe(ExcelColor.FromHex("#DCE6F1").ToArgb(), because: "row 3 is odd");
        }

        async Task<string> WriteWorkbookAsync(string name, Func<Stream, Task> write)
        {
            string path = Path.Combine(_directory, name + ".xlsx");

            using (FileStream stream = new(path, FileMode.Create, FileAccess.Write))
            {
                await write(stream);
            }

            return path;
        }

        static int HeaderColumn(IXLWorksheet sheet, string header) =>
            sheet.Row(1).CellsUsed().Single(c => c.GetText() == header).Address.ColumnNumber;

        static IXLCell At(IXLWorksheet sheet, int row, string header) => sheet.Cell(row, HeaderColumn(sheet, header));

        const int SampleIntervalMilliseconds = 20;

        // Samples live heap (forced full collection) on a background thread for the whole action and returns the
        // highest reading above the pre-action baseline. Retained-after-the-fact memory would miss a buffer that
        // is garbage by the time the action ends.
        static async Task<long> MeasurePeakRetainedBytesAsync(Func<Task> action)
        {
            Collect();
            long baseline = GC.GetTotalMemory(forceFullCollection: true);
            long peak = baseline;
            bool sampling = true;

            Thread sampler = new(() =>
            {
                while (Volatile.Read(ref sampling))
                {
                    peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true));
                    Thread.Sleep(SampleIntervalMilliseconds);
                }
            });

            sampler.Start();
            try
            {
                await action().ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref sampling, false);
                sampler.Join();
            }

            return peak - baseline;

            static void Collect()
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
        }

        static IEnumerable<MemoryRow> GenerateMemoryRows(int count)
        {
            DateTime baseDate = new(2026, 1, 1);

            for (int i = 0; i < count; ++i)
            {
                yield return new MemoryRow { Id = i, Name = $"Row {i}", Amount = i * 1.5m, When = baseDate.AddDays(i % 365) };
            }
        }

        /// <summary>
        /// Wraps a data source that can only be enumerated once, to prove the writer never re-enumerates it -
        /// even under AutoFitMode.Exact, whose temp-file write is the only pass over the source.
        /// </summary>
        sealed class SingleUseAsyncEnumerable<T>(T[] source) : IAsyncEnumerable<T>
        {
            bool _consumed;

            public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            {
                if (_consumed)
                {
                    throw new InvalidOperationException("This sequence has already been enumerated once.");
                }

                _consumed = true;
                return source.ToAsyncEnumerable().GetAsyncEnumerator(cancellationToken);
            }
        }
    }

#nullable disable

    public class MemoryRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal Amount { get; set; }
        public DateTime When { get; set; }
    }

    public enum ReportStatus
    {
        Pending,
        Approved,
        Rejected
    }

    public class AllTypesRow
    {
        public string Text { get; set; }
        public int IntValue { get; set; }
        public long LongValue { get; set; }
        public short ShortValue { get; set; }
        public byte ByteValue { get; set; }
        public sbyte SByteValue { get; set; }
        public uint UIntValue { get; set; }
        public ulong ULongValue { get; set; }
        public double DoubleValue { get; set; }
        public decimal DecimalValue { get; set; }
        public bool BoolValue { get; set; }
        public DateTime DateValue { get; set; }
        public ReportStatus Status { get; set; }
        public Guid Identifier { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTimeOffset Offset { get; set; }
        public char Initial { get; set; }
        public string Note { get; set; }
    }

    public class DateAndTimeRow
    {
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; }
        public DateOnly? OptionalDay { get; set; }
        public TimeOnly? OptionalTime { get; set; }
    }

    public class StreamRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal Amount { get; set; }
        public DateTime When { get; set; }
        public string Note { get; set; }
    }

    public class FullReportRow
    {
        public string Text { get; set; }
        public int Int { get; set; }
        public long Long { get; set; }
        public short Short { get; set; }
        public byte Byte { get; set; }
        public sbyte SByte { get; set; }
        public uint UInt { get; set; }
        public ulong ULong { get; set; }
        public float Float { get; set; }
        public double Double { get; set; }
        public decimal Decimal { get; set; }
        public bool Bool { get; set; }
        public DateTime Date { get; set; }
        public DateTime? OptionalDate { get; set; }
        public ReportStatus Status { get; set; }
        public Guid Id { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTimeOffset Offset { get; set; }
        public char Initial { get; set; }
        public string Link { get; set; }
        public string Note { get; set; }
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; }
    }

    public class CatalogRow
    {
        [ExcelField(3)]
        public int Quantity { get; set; }

        [ExcelField("Codice", Order = 1)]
        public string Code { get; set; }

        [ExcelField("Sito web", Order = 2)]
        public string Website { get; set; }

        [ExcelField("Note interne", Order = 4)]
        public string InternalNote { get; set; }
    }

    public class AttributedRoundTripRow
    {
        [ExcelField("Codice", Order = 5)]
        public string Code { get; set; }

        [ExcelField(1)]
        public int Id { get; set; }

        [ExcelField("Nota")]
        public string Note { get; set; }
    }
}
