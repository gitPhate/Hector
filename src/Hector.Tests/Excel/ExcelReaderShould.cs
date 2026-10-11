using System.Globalization;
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
        public async Task ConvertCellsWithTheInvariantCultureRegardlessOfTheCurrentCulture()
        {
            // Arrange
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            try
            {
                using MemoryStream workbook = BuildWorkbook(ws =>
                {
                    ws.Cells[1, 1].Value = "Name";
                    ws.Cells[1, 2].Value = "Score";
                    ws.Cells[2, 1].Value = 1.5;
                    ws.Cells[2, 2].Value = "1.5";
                });

                // Act
                Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

                // Assert
                people.Should().BeEquivalentTo(new Person[]
                {
                    new() { Name = "1.5", Score = 1.5m }
                });
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });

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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.SkipHeader });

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
            OrderedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<OrderedRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });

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
            LocalizedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<LocalizedRow>(workbook);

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
            PartiallyAttributedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<PartiallyAttributedRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });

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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[]
            {
                new() { Name = "Anna", Score = 12.5m }
            });
        }

        [Fact]
        public async Task ReportTheCellToTheConversionErrorHandlerAndUseItsReturnValue()
        {
            // Arrange: "abc" cannot become a decimal
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 2].Value = "BirthDate";
                ws.Cells[1, 3].Value = "Score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 3].Value = "abc";
            });
            List<(ExcelConversionError Error, Exception Exception)> reported = [];
            ExcelReaderOptions options = new()
            {
                ConversionErrorHandler = (error, exception) =>
                {
                    reported.Add((error, exception));
                    return -1m;
                }
            };

            // Act
            Person[] people = await new ExcelReader(options).GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Single().Score.Should().Be(-1m);
            (ExcelConversionError error, Exception exception) = reported.Single();
            error.Property.Name.Should().Be("Score");
            error.Row.Should().Be(2);
            error.Column.Should().Be(3);
            error.CellValue.Should().Be("abc");
            exception.Should().BeOfType<FormatException>();
        }

        [Theory]
        [InlineData(HeaderMode.HasHeader)]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task LeaveGetOnlyPropertyColumnsUnreadWithoutShiftingTheOtherColumns(HeaderMode headerMode)
        {
            // Arrange: the writer exports Doubled between Amount and Label; its cell holds a stale value
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                int firstDataRow = 1;
                if (headerMode != HeaderMode.NoHeader)
                {
                    ws.Cells[1, 1].Value = "Amount";
                    ws.Cells[1, 2].Value = "Doubled";
                    ws.Cells[1, 3].Value = "Label";
                    firstDataRow = 2;
                }

                ws.Cells[firstDataRow, 1].Value = 5;
                ws.Cells[firstDataRow, 2].Value = 999;
                ws.Cells[firstDataRow, 3].Value = "five";
            });

            // Act
            ComputedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<ComputedRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = headerMode });

            // Assert
            ComputedRow row = rows.Single();
            row.Amount.Should().Be(5);
            row.Doubled.Should().Be(10, because: "the class computes it, the cell is ignored");
            row.Label.Should().Be("five");
        }

        [Fact]
        public async Task SkipBlankRowsAndKeepReadingTheRowsAfterThem()
        {
            // Arrange: row 3 is blank, row 4 comes after it
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[2, 1].Value = "x";
                ws.Cells[4, 1].Value = "after";
            });

            // Act
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Select(p => p.Name).Should().Equal("x", "after");
        }

        [Fact]
        public async Task ReportFormulaErrorCellsToTheConversionErrorHandlerAndKeepReading()
        {
            // Arrange: row 2 holds a #N/A cell, row 3 is a regular row
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 2].Value = "BirthDate";
                ws.Cells[1, 3].Value = "Score";
                ws.Cells[2, 1].Value = "Anna";
                ws.Cells[2, 3].Value = ExcelErrorValue.Create(eErrorType.NA);
                ws.Cells[3, 1].Value = "Bruno";
                ws.Cells[3, 3].Value = 7;
            });
            List<(ExcelConversionError Error, Exception Exception)> reported = [];
            ExcelReaderOptions options = new()
            {
                ConversionErrorHandler = (error, exception) =>
                {
                    reported.Add((error, exception));
                    return -1m;
                }
            };

            // Act
            Person[] people = await new ExcelReader(options).GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Select(p => p.Score).Should().Equal(-1m, 7m);
            (ExcelConversionError error, Exception exception) = reported.Single();
            error.Property.Name.Should().Be("Score");
            error.Row.Should().Be(2);
            error.Column.Should().Be(3);
            error.CellValue.Should().BeNull();
            exception.Should().BeOfType<Sylvan.Data.Excel.ExcelFormulaException>();
        }

        [Fact]
        public async Task LetTheConversionErrorHandlerAbortTheRead()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Name";
                ws.Cells[1, 2].Value = "BirthDate";
                ws.Cells[1, 3].Value = "Score";
                ws.Cells[2, 3].Value = "abc";
            });
            ExcelReaderOptions options = new()
            {
                ConversionErrorHandler = (error, exception) => throw new InvalidOperationException($"{error.Property.Name}@{error.Row}")
            };

            // Act
            Func<Task> reading = () => new ExcelReader(options).GetExcelWorksheetAsync<Person>(workbook).AsTask();

            // Assert
            await reading.Should().ThrowAsync<InvalidOperationException>().WithMessage("Score@2");
        }

        [Fact]
        public async Task DefaultValuesThatOverflowOrAreNotValidEnumNamesInsteadOfAbortingTheRead()
        {
            // Arrange: 3e10 overflows an int; "Purple" is not a Colour
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Count";
                ws.Cells[1, 2].Value = "Colour";
                ws.Cells[2, 1].Value = 3e10;
                ws.Cells[2, 2].Value = "Purple";
                ws.Cells[3, 1].Value = 7;
                ws.Cells[3, 2].Value = "Green";
            });

            // Act
            ColouredRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<ColouredRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new ColouredRow[]
            {
                new() { Count = 0, Colour = ReadValueShould.Colour.Red },
                new() { Count = 7, Colour = ReadValueShould.Colour.Green }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public async Task UseTheReaderWorksheetOptionsUnlessTheCallOverridesThem()
        {
            // Arrange: the reader is configured for header-less sheets, one call overrides that
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Label";
                ws.Cells[2, 1].Value = "data";
            });
            ExcelReader reader = new(new ExcelReaderOptions { Worksheet = new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader } });

            // Act
            SequenceRow[] globalNoHeader = await reader.GetExcelWorksheetAsync<SequenceRow>(new MemoryStream(workbook.ToArray()));
            SequenceRow[] overridden = await reader.GetExcelWorksheetAsync<SequenceRow>(new MemoryStream(workbook.ToArray()), new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.SkipHeader });

            // Assert
            globalNoHeader.Select(x => x.Label).Should().Equal("Label", "data");
            overridden.Select(x => x.Label).Should().Equal("data");
        }

        [Fact]
        public async Task ReadTheSheetByNameEvenWhenAnIndexIsGivenAndTheFirstSheetWhenNeitherIs()
        {
            // Arrange
            using MemoryStream workbook = new();
            using (ExcelPackage package = new())
            {
                ExcelWorksheet first = package.Workbook.Worksheets.Add("First");
                first.Cells[1, 1].Value = "Label";
                first.Cells[2, 1].Value = "from first";
                ExcelWorksheet second = package.Workbook.Worksheets.Add("Second");
                second.Cells[1, 1].Value = "Label";
                second.Cells[2, 1].Value = "from second";
                package.SaveAs(workbook);
            }

            // Act
            SequenceRow[] byDefault = await new ExcelReader().GetExcelWorksheetAsync<SequenceRow>(new MemoryStream(workbook.ToArray()));
            SequenceRow[] byName = await new ExcelReader().GetExcelWorksheetAsync<SequenceRow>(new MemoryStream(workbook.ToArray()), new ExcelWorksheetReadOptions { SheetIndex = 0, SheetName = "Second" });

            // Assert
            byDefault.Single().Label.Should().Be("from first");
            byName.Single().Label.Should().Be("from second");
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
            LocalizedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<LocalizedRow>(workbook);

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
            Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<LocalizedRow>(workbook).AsTask();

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
            LocalizedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<LocalizedRow>(workbook);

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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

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
            Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<TrailingRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader }).AsTask();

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
            Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<DuplicateOrderRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader }).AsTask();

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
            SparseOrderRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<SparseOrderRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });

            // Assert
            rows.Should().BeEquivalentTo(new SparseOrderRow[]
            {
                new() { Id = 1, Name = "Anna" }
            });
        }

        [Fact]
        public async Task ReadNameOnlyAttributedPropertiesByRankWhenTheFileHasNoHeader()
        {
            // Arrange: LocalizedRow declares column names but no order, so it falls back to declaration order
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "R01";
                ws.Cells[1, 2].Value = "Reso cliente";
            });

            // Act
            LocalizedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<LocalizedRow>(workbook, new ExcelWorksheetReadOptions { HeaderMode = HeaderMode.NoHeader });

            // Assert
            rows.Should().BeEquivalentTo(new LocalizedRow[]
            {
                new() { Code = "R01", Description = "Reso cliente" }
            });
        }

        [Fact]
        public async Task MatchColumnNamesAgainstTheHeaderEvenWhenAnOrderIsDeclared()
        {
            // Arrange: NamedOrderedRow declares Order 1 for Code, but the header lists Description first
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cells[1, 1].Value = "Descrizione";
                ws.Cells[1, 2].Value = "Codice";
                ws.Cells[2, 1].Value = "Reso cliente";
                ws.Cells[2, 2].Value = "R01";
            });

            // Act
            NamedOrderedRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<NamedOrderedRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new NamedOrderedRow[]
            {
                new() { Code = "R01", Description = "Reso cliente" }
            });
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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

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
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(nonSeekableWorkbook);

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
            Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<Person>(source).AsTask();

            // Assert
            await reading.Should().ThrowAsync<IOException>().WithMessage("connection dropped");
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

    public class NamedOrderedRow
    {
        [ExcelField("Codice", Order = 1)]
        public string Code { get; set; }

        [ExcelField("Descrizione", Order = 2)]
        public string Description { get; set; }
    }

    public class ColouredRow
    {
        public int Count { get; set; }
        public ReadValueShould.Colour Colour { get; set; }
    }

    public class ComputedRow
    {
        public int Amount { get; set; }
        public int Doubled => Amount * 2;
        public string Label { get; set; }
    }

    public class SequenceRow
    {
        public string Label { get; set; }
    }
}
