using FluentAssertions;
using OfficeOpenXml;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelReaderShould
    {
        static ExcelReaderShould()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        }

        /// <summary>
        /// Builds an in-memory xlsx workbook with a single sheet, so tests never depend on files on disk.
        /// </summary>
        static MemoryStream BuildWorkbook(Action<ExcelWorksheet> fillCells)
        {
            MemoryStream stream = new();
            using (ExcelPackage package = new())
            {
                ExcelWorksheet worksheet = package.Workbook.Worksheets.Add("Sheet1");
                fillCells(worksheet);
                package.SaveAs(stream);
            }

            stream.Position = 0;
            return stream;
        }

        [Fact]
        public void MapColumnsByHeaderNamesIgnoringCase()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "name";
                ws.Cells[1, 2].Value = "BIRTHDATE";
                ws.Cells[1, 3].Value = "score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 2].Value = new DateTime(2026, 1, 10);
                ws.Cells[2, 3].Value = 12.5;
                ws.Cells[3, 1].Value = "Bruno";
                ws.Cells[3, 2].Value = new DateTime(2026, 2, 20);
                ws.Cells[3, 3].Value = 7;
            });

            // Act
            Person[] people = ExcelReader.GetExcelWorksheet<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m },
                new() { Name = "Bruno", BirthDate = new(2026, 2, 20), Score = 7m }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public void MapColumnsByPropertyDeclarationOrderWhenTheFileHasNoHeader()
        {
            // Arrange: columns laid out in the declaration order of Person (Name, BirthDate, Score)
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Anna";
                ws.Cells[1, 2].Value = new DateTime(2026, 1, 10);
                ws.Cells[1, 3].Value = 12.5;
            });

            // Act
            Person[] people = ExcelReader.GetExcelWorksheet<Person>(workbook, HeaderMode.NoHeader);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m }
            });
        }

        [Fact]
        public void MapColumnsByPropertyDeclarationOrderSkippingTheHeaderRowWhenSkipHeaderIsUsed()
        {
            // Arrange: a real header row is present but must be skipped, not used for mapping
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 2].Value = "BirthDate";
                ws.Cells[1, 3].Value = "Score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 2].Value = new DateTime(2026, 1, 10);
                ws.Cells[2, 3].Value = 12.5;
            });

            // Act
            Person[] people = ExcelReader.GetExcelWorksheet<Person>(workbook, HeaderMode.SkipHeader);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m }
            });
        }

        [Fact]
        public void MapColumnsByAttributeOrderRegardlessOfDeclarationOrder()
        {
            // Arrange: OrderedRow declares Name before Id, but the attributes put Id in the first column
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = 1;
                ws.Cells[1, 2].Value = "Anna";
                ws.Cells[2, 1].Value = 2;
                ws.Cells[2, 2].Value = "Bruno";
            });

            // Act
            OrderedRow[] rows = ExcelReader.GetExcelWorksheet<OrderedRow>(workbook, HeaderMode.NoHeader);

            // Assert
            rows.Should().BeEquivalentTo(new OrderedRow[]
            {
                new() { Id = 1, Name = "Anna" },
                new() { Id = 2, Name = "Bruno" }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public void MapColumnsByAttributeNamesUsingTheFileHeader()
        {
            // Arrange: header uses the attribute column names, in an order different from the property declaration
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Descrizione";
                ws.Cells[1, 2].Value = "Codice";
                ws.Cells[2, 1].Value = "Reso cliente";
                ws.Cells[2, 2].Value = "R01";
            });

            // Act
            LocalizedRow[] rows = ExcelReader.GetExcelWorksheet<LocalizedRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new LocalizedRow[]
            {
                new() { Code = "R01", Description = "Reso cliente" }
            });
        }

        [Fact]
        public void UseTypeDefaultsForEmptyCells()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 2].Value = "BirthDate";
                ws.Cells[1, 3].Value = "Score";
                ws.Cells[2, 1].Value = "Anna"; // BirthDate and Score left empty
            });

            // Act
            Person[] people = ExcelReader.GetExcelWorksheet<Person>(workbook);

            // Assert
            people.Should().ContainSingle();
            people[0].Name.Should().Be("Anna");
            people[0].BirthDate.Should().Be(default);
            people[0].Score.Should().Be(0m);
        }

        [Fact]
        public void ThrowWhenAttributedPropertiesHaveNoOrderAndTheFileHasNoHeader()
        {
            // Arrange: LocalizedRow maps by column name only, which requires a header row
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Reso cliente";
                ws.Cells[1, 2].Value = "R01";
            });

            // Act
            Action readingWithoutHeader = () => ExcelReader.GetExcelWorksheet<LocalizedRow>(workbook, HeaderMode.NoHeader);

            // Assert
            readingWithoutHeader.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public async Task ReadAsynchronouslyFromASeekableStream()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "name";
                ws.Cells[1, 2].Value = "BIRTHDATE";
                ws.Cells[1, 3].Value = "score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 2].Value = new DateTime(2026, 1, 10);
                ws.Cells[2, 3].Value = 12.5;
            });

            // Act
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m }
            });
        }

        [Fact]
        public async Task ReadAsynchronouslyFromANonSeekableStreamViaATempFileCopy()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "name";
                ws.Cells[1, 2].Value = "BIRTHDATE";
                ws.Cells[1, 3].Value = "score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 2].Value = new DateTime(2026, 1, 10);
                ws.Cells[2, 3].Value = 12.5;
            });
            using NonSeekableStream nonSeekableWorkbook = new(workbook);

            // Act
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(nonSeekableWorkbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m }
            });
        }

        /// <summary>
        /// Wraps a seekable stream to simulate a genuinely forward-only source (e.g. a network stream), so
        /// tests can exercise the async temp-file-copy path rather than the already-seekable shortcut.
        /// </summary>
        sealed class NonSeekableStream(Stream inner) : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() => inner.Flush();
            public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }

#nullable disable

    public class Person
    {
        public string Name { get; set; }
        public DateTime BirthDate { get; set; }
        public decimal Score { get; set; }
    }

    public class OrderedRow
    {
        [ExcelField(2)]
        public string Name { get; set; }

        [ExcelField(1)]
        public int Id { get; set; }
    }

    public class LocalizedRow
    {
        [ExcelField("Codice")]
        public string Code { get; set; }

        [ExcelField("Descrizione")]
        public string Description { get; set; }
    }
}
