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
        public async Task MapColumnsByHeaderNamesIgnoringCase()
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
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m },
                new() { Name = "Bruno", BirthDate = new(2026, 2, 20), Score = 7m }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public async Task MapColumnsByPropertyDeclarationOrderWhenTheFileHasNoHeader()
        {
            // Arrange: columns laid out in the declaration order of Person (Name, BirthDate, Score)
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Anna";
                ws.Cells[1, 2].Value = new DateTime(2026, 1, 10);
                ws.Cells[1, 3].Value = 12.5;
            });

            // Act
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook, HeaderMode.NoHeader);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m }
            });
        }

        [Fact]
        public async Task MapColumnsByPropertyDeclarationOrderSkippingTheHeaderRowWhenSkipHeaderIsUsed()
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
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook, HeaderMode.SkipHeader);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", BirthDate = new(2026, 1, 10), Score = 12.5m }
            });
        }

        [Fact]
        public async Task MapColumnsByAttributeOrderRegardlessOfDeclarationOrder()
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
            OrderedRow[] rows = await ExcelReader.GetExcelWorksheetAsync<OrderedRow>(workbook, HeaderMode.NoHeader);

            // Assert
            rows.Should().BeEquivalentTo(new OrderedRow[]
            {
                new() { Id = 1, Name = "Anna" },
                new() { Id = 2, Name = "Bruno" }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public async Task MapColumnsByAttributeNamesUsingTheFileHeader()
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
            LocalizedRow[] rows = await ExcelReader.GetExcelWorksheetAsync<LocalizedRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new LocalizedRow[]
            {
                new() { Code = "R01", Description = "Reso cliente" }
            });
        }

        [Fact]
        public async Task IgnorePropertiesWithoutExcelFieldWhenOnlySomeAreAttributed()
        {
            // Arrange: Note has no [ExcelField], so it is not part of the sheet and must keep its default
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = 1;
                ws.Cells[1, 2].Value = "Anna";
            });

            // Act
            PartiallyAttributedRow[] rows = await ExcelReader.GetExcelWorksheetAsync<PartiallyAttributedRow>(workbook, HeaderMode.NoHeader);

            // Assert
            rows.Should().BeEquivalentTo(new PartiallyAttributedRow[]
            {
                new() { Id = 1, Name = "Anna", Note = null }
            });
        }

        [Fact]
        public async Task SkipColumnsWithABlankHeaderAndStillMapTheOthers()
        {
            // Arrange: column 2 is a spacer with no header but with data
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 3].Value = "Score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 2].Value = "ignored";
                ws.Cells[2, 3].Value = 12.5;
            });

            // Act
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", Score = 12.5m }
            });
        }

        [Fact]
        public async Task ReadWorksheetsWhoseTrailingEmptyCellsAreStyled()
        {
            // Arrange: formatted but empty cells to the right of the data must not count as columns
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 2].Value = "Score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 2].Value = 12.5;
                ws.Cells[1, 3, 3, 4].Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            });

            // Act
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", Score = 12.5m }
            });
        }

        [Fact]
        public async Task MatchAttributeColumnNamesIgnoringCase()
        {
            // Arrange: LocalizedRow declares "Codice" and "Descrizione"
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "CODICE";
                ws.Cells[1, 2].Value = "descrizione";
                ws.Cells[2, 1].Value = "R01";
                ws.Cells[2, 2].Value = "Reso cliente";
            });

            // Act
            LocalizedRow[] rows = await ExcelReader.GetExcelWorksheetAsync<LocalizedRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new LocalizedRow[]
            {
                new() { Code = "R01", Description = "Reso cliente" }
            });
        }

        [Fact]
        public async Task ThrowWhenAnAttributedColumnNameAppearsTwiceInTheHeader()
        {
            // Arrange: "Codice" is ambiguous, "Descrizione" is not
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Codice";
                ws.Cells[1, 2].Value = "Descrizione";
                ws.Cells[1, 3].Value = "codice";
            });

            // Act
            Func<Task> reading = () => ExcelReader.GetExcelWorksheetAsync<LocalizedRow>(workbook).AsTask();

            // Assert
            (await reading.Should().ThrowAsync<NotSupportedException>()).WithMessage("*'Codice'*'Code'*more than once*");
        }

        [Fact]
        public async Task IgnoreDuplicateHeaderNamesNoAttributedPropertyAsksFor()
        {
            // Arrange: the duplicated "Note" column is not declared by LocalizedRow
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Codice";
                ws.Cells[1, 2].Value = "Descrizione";
                ws.Cells[1, 3].Value = "Note";
                ws.Cells[1, 4].Value = "Note";
                ws.Cells[2, 1].Value = "R01";
                ws.Cells[2, 2].Value = "Reso cliente";
            });

            // Act
            LocalizedRow[] rows = await ExcelReader.GetExcelWorksheetAsync<LocalizedRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new LocalizedRow[]
            {
                new() { Code = "R01", Description = "Reso cliente" }
            });
        }

        [Fact]
        public async Task UseTypeDefaultsForEmptyCells()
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
            Person[] people = await ExcelReader.GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().ContainSingle();
            people[0].Name.Should().Be("Anna");
            people[0].BirthDate.Should().Be(default);
            people[0].Score.Should().Be(0m);
        }

        [Fact]
        public async Task ThrowNamingThePropertyWhenThereAreMoreOrderedPropertiesThanColumns()
        {
            // Arrange: the sheet has two columns, TrailingRow has three ordered properties
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = 1;
                ws.Cells[1, 2].Value = "Anna";
            });

            // Act
            Func<Task> reading = () => ExcelReader.GetExcelWorksheetAsync<TrailingRow>(workbook, HeaderMode.NoHeader).AsTask();

            // Assert
            (await reading.Should().ThrowAsync<NotSupportedException>()).WithMessage("*'Extra'*Order = 30*");
        }

        [Fact]
        public async Task ThrowNamingBothPropertiesWhenTwoShareTheSameOrder()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = 1;
                ws.Cells[1, 2].Value = "Anna";
            });

            // Act
            Func<Task> reading = () => ExcelReader.GetExcelWorksheetAsync<DuplicateOrderRow>(workbook, HeaderMode.NoHeader).AsTask();

            // Assert
            (await reading.Should().ThrowAsync<NotSupportedException>()).WithMessage("*'First'*'Second'*");
        }

        [Fact]
        public async Task ReadOrderedPropertiesPositionallyByRankWhateverTheOrderValues()
        {
            // Arrange: Order is a sort key, not a column number: Id (10) is read before Name (400)
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = 1;
                ws.Cells[1, 2].Value = "Anna";
            });

            // Act
            SparseOrderRow[] rows = await ExcelReader.GetExcelWorksheetAsync<SparseOrderRow>(workbook, HeaderMode.NoHeader);

            // Assert
            rows.Should().BeEquivalentTo(new SparseOrderRow[]
            {
                new() { Id = 1, Name = "Anna" }
            });
        }

        [Fact]
        public async Task ThrowWhenAttributedPropertiesHaveNoOrderAndTheFileHasNoHeader()
        {
            // Arrange: LocalizedRow maps by column name only, which requires a header row
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Reso cliente";
                ws.Cells[1, 2].Value = "R01";
            });

            // Act
            Func<Task> readingWithoutHeader = () => ExcelReader.GetExcelWorksheetAsync<LocalizedRow>(workbook, HeaderMode.NoHeader).AsTask();

            // Assert
            await readingWithoutHeader.Should().ThrowAsync<NotSupportedException>();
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

        [Fact]
        public void PropagateTheOriginalErrorWhenStagingANonSeekableStreamFails()
        {
            // Arrange
            using FailingNonSeekableStream source = new();

            // Act
            Action reading = () => ExcelReader.GetSheetNames(source);

            // Assert
            reading.Should().Throw<IOException>().WithMessage("connection dropped");
        }

        [Fact]
        public async Task PropagateTheOriginalErrorWhenStagingANonSeekableStreamFailsAsynchronously()
        {
            // Arrange
            using FailingNonSeekableStream source = new();

            // Act
            Func<Task> reading = () => ExcelReader.GetExcelWorksheetAsync<Person>(source).AsTask();

            // Assert
            await reading.Should().ThrowAsync<IOException>().WithMessage("connection dropped");
        }

        [Fact]
        public async Task StopReadingAtTheFirstBlankRowAndIgnoreAnyTrailingData()
        {
            // Arrange: row 2 has data, row 3 is left entirely empty, row 4 has data again after the gap
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Label";
                ws.Cells[2, 1].Value = "First";
                ws.Cells[4, 1].Value = "ShouldNeverBeRead";
            });

            // Act
            SequenceRow[] rows = await ExcelReader.GetExcelWorksheetAsync<SequenceRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new SequenceRow[] { new() { Label = "First" } });
        }

        /// <summary>
        /// A forward-only source whose reads fail, to exercise the temp-file staging error path. Overriding the
        /// byte[] reads is enough: the base Stream forwards the Span/Memory overloads to them on every target.
        /// </summary>
        sealed class FailingNonSeekableStream : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new IOException("connection dropped");
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                Task.FromException<int>(new IOException("connection dropped"));
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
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

    public class PartiallyAttributedRow
    {
        public string Note { get; set; }

        [ExcelField(2)]
        public string Name { get; set; }

        [ExcelField(1)]
        public int Id { get; set; }
    }

    public class TrailingRow
    {
        [ExcelField(10)]
        public int Id { get; set; }

        [ExcelField(20)]
        public string Name { get; set; }

        [ExcelField(30)]
        public string Extra { get; set; }
    }

    public class SparseOrderRow
    {
        [ExcelField(400)]
        public string Name { get; set; }

        [ExcelField(10)]
        public int Id { get; set; }
    }

    public class DuplicateOrderRow
    {
        [ExcelField(2)]
        public int First { get; set; }

        [ExcelField(2)]
        public string Second { get; set; }
    }

    public class LocalizedRow
    {
        [ExcelField("Codice")]
        public string Code { get; set; }

        [ExcelField("Descrizione")]
        public string Description { get; set; }
    }

    public class SequenceRow
    {
        public string Label { get; set; }
    }
}
