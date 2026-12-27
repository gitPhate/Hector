using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;
using Hector.Testing.Support;

namespace Hector.Excel.Tests
{
    public class ExcelReaderShould
    {
        /// <summary>
        /// Builds an in-memory xlsx workbook with a single sheet, so tests never depend on files on disk.
        /// </summary>
        static MemoryStream BuildWorkbook(Action<IXLWorksheet> fillCells)
        {
            MemoryStream stream = new();
            using (XLWorkbook package = new())
            {
                IXLWorksheet worksheet = package.Worksheets.Add("Sheet1");
                fillCells(worksheet);
                package.SaveAs(stream);
            }

            stream.Position = 0;
            return stream;
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_CurrentCulture_ConvertsWithInvariantCulture()
        {
            // Arrange
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            try
            {
                using MemoryStream workbook = BuildWorkbook(ws =>
                {
                    ws.Cell(1, 1).Value = "Name";
                    ws.Cell(1, 2).Value = "BirthDate";
                    ws.Cell(1, 3).Value = "Score";
                    ws.Cell(2, 1).Value = 1.5;
                    ws.Cell(2, 3).Value = "1.5";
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
        public async Task GetExcelWorksheetAsync_TrailingEmptyStyledCells_ReadsWorksheet()
        {
            // Arrange: formatted but empty cells to the right of the data must not count as columns
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Name";
                ws.Cell(1, 2).Value = "BirthDate";
                ws.Cell(1, 3).Value = "Score";
                ws.Cell(2, 1).Value = "Anna";
                ws.Cell(2, 3).Value = 12.5;
                ws.Range(1, 4, 3, 5).Style.Fill.PatternType = XLFillPatternValues.Solid;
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
        public async Task GetExcelWorksheetAsync_ConversionError_ReportsCellAndUsesHandlerValue()
        {
            // Arrange: "abc" cannot become a decimal
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Name";
                ws.Cell(1, 2).Value = "BirthDate";
                ws.Cell(1, 3).Value = "Score";
                ws.Cell(2, 1).Value = "Anna";
                ws.Cell(2, 3).Value = "abc";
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

        [Fact]
        public async Task GetExcelWorksheetAsync_BlankRows_SkipsAndKeepsReading()
        {
            // Arrange: row 3 is blank, row 4 comes after it
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Name";
                ws.Cell(1, 2).Value = "BirthDate";
                ws.Cell(1, 3).Value = "Score";
                ws.Cell(2, 1).Value = "x";
                ws.Cell(4, 1).Value = "after";
            });

            // Act
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Select(p => p.Name).Should().Equal("x", "after");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_FormulaErrorCells_ReportsToHandlerAndKeepsReading()
        {
            // Arrange: row 2 holds a #N/A cell, row 3 is a regular row
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Name";
                ws.Cell(1, 2).Value = "BirthDate";
                ws.Cell(1, 3).Value = "Score";
                ws.Cell(2, 1).Value = "Anna";
                ws.Cell(2, 3).Value = XLError.NoValueAvailable;
                ws.Cell(3, 1).Value = "Bruno";
                ws.Cell(3, 3).Value = 7;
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
        public async Task GetExcelWorksheetAsync_HandlerAbortsRead_Throws()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Name";
                ws.Cell(1, 2).Value = "BirthDate";
                ws.Cell(1, 3).Value = "Score";
                ws.Cell(2, 3).Value = "abc";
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
        public async Task GetExcelWorksheetAsync_OverflowingOrInvalidEnumValues_DefaultsInsteadOfAborting()
        {
            // Arrange: 3e10 overflows an int; "Purple" is not a Colour
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Count";
                ws.Cell(1, 2).Value = "Colour";
                ws.Cell(2, 1).Value = 3e10;
                ws.Cell(2, 2).Value = "Purple";
                ws.Cell(3, 1).Value = 7;
                ws.Cell(3, 2).Value = "Green";
            });

            // Act
            ColouredRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<ColouredRow>(workbook);

            // Assert
            rows.Should().BeEquivalentTo(new ColouredRow[]
            {
                new() { Count = 0, Colour = Colour.Red },
                new() { Count = 7, Colour = Colour.Green }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_WorksheetOptions_UsedUnlessCallOverrides()
        {
            // Arrange: the reader is configured for header-less sheets, one call overrides that
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Label";
                ws.Cell(2, 1).Value = "data";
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
        public async Task GetExcelWorksheetAsync_EmptyCells_UsesTypeDefaults()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Name";
                ws.Cell(1, 2).Value = "BirthDate";
                ws.Cell(1, 3).Value = "Score";
                ws.Cell(2, 1).Value = "Anna"; // BirthDate and Score left empty
            });

            // Act
            Person[] people = await new ExcelReader().GetExcelWorksheetAsync<Person>(workbook);

            // Assert
            people.Should().BeEquivalentTo(new Person[] { new() { Name = "Anna" } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_SeekableStream_ReadsAsynchronously()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "name";
                ws.Cell(1, 2).Value = "BIRTHDATE";
                ws.Cell(1, 3).Value = "score";
                ws.Cell(2, 1).Value = "Anna";
                ws.Cell(2, 2).Value = new DateTime(2026, 1, 10);
                ws.Cell(2, 3).Value = 12.5;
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
        public async Task GetExcelWorksheetAsync_NonSeekableStream_ReadsViaTempFileCopy()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "name";
                ws.Cell(1, 2).Value = "BIRTHDATE";
                ws.Cell(1, 3).Value = "score";
                ws.Cell(2, 1).Value = "Anna";
                ws.Cell(2, 2).Value = new DateTime(2026, 1, 10);
                ws.Cell(2, 3).Value = 12.5;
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
        public async Task GetExcelWorksheetAsync_NonSeekableStagingFailsAsync_PropagatesOriginalError()
        {
            // Arrange
            using FailingNonSeekableStream source = new();

            // Act
            Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<Person>(source).AsTask();

            // Assert
            await reading.Should().ThrowAsync<IOException>().WithMessage("connection dropped");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_StreamThatIsNotExcel_Throws()
        {
            // Arrange
            using MemoryStream source = new("Name,BirthDate,Score"u8.ToArray());

            // Act
            Func<Task> reading = () => new ExcelReader().GetExcelWorksheetAsync<Person>(source).AsTask();

            // Assert
            await reading.Should().ThrowAsync<NotSupportedException>();
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_CallerStream_IsLeftOpen()
        {
            // Arrange
            using MemoryStream workbook = Workbooks.LabelSheets("First");

            // Act
            await new ExcelReader().GetExcelWorksheetAsync<SequenceRow>(workbook);

            // Assert
            workbook.CanRead.Should().BeTrue();
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_HeaderOnlySheet_ReturnsEmptyArray()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws => ws.Cell(1, 1).Value = "Label");

            // Act
            SequenceRow[] rows = await new ExcelReader().GetExcelWorksheetAsync<SequenceRow>(workbook);

            // Assert
            rows.Should().BeEmpty();
        }

        [Fact]
        public async Task EnumerateExcelWorksheetAsync_CancelledDuringEnumeration_Throws()
        {
            // Arrange
            using MemoryStream workbook = BuildWorkbook(ws =>
            {
                ws.Cell(1, 1).Value = "Label";
                ws.Cell(2, 1).Value = "a";
                ws.Cell(3, 1).Value = "b";
            });
            using CancellationTokenSource cancellation = new();

            // Act
            Func<Task> reading = async () =>
            {
                await foreach (SequenceRow row in new ExcelReader().EnumerateExcelWorksheetAsync<SequenceRow>(workbook, ct: cancellation.Token))
                {
                    cancellation.Cancel();
                }
            };

            // Assert
            await reading.Should().ThrowAsync<OperationCanceledException>();
        }
    }
}
