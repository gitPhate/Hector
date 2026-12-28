using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests
{
    /// <summary>
    /// The rules that map worksheet columns to the properties of the class, per HeaderMode and per kind of class.
    /// </summary>
    public class ExcelReaderColumnMappingShould
    {
        /// <summary>
        /// Builds an in-memory workbook: the header (when given) on row 1, then one row per entry. A null cell is left empty.
        /// </summary>
        static MemoryStream Sheet(string?[]? header, params object?[][] rows)
        {
            MemoryStream stream = new();
            using (XLWorkbook package = new())
            {
                IXLWorksheet worksheet = package.Worksheets.Add("Sheet1");
                int rowNumber = 1;

                if (header is not null)
                {
                    WriteRow(worksheet, rowNumber++, header);
                }

                foreach (object?[] row in rows)
                {
                    WriteRow(worksheet, rowNumber++, row);
                }

                package.SaveAs(stream);
            }

            stream.Position = 0;
            return stream;
        }

        static void WriteRow(IXLWorksheet worksheet, int rowNumber, object?[] values)
        {
            for (int column = 0; column < values.Length; ++column)
            {
                if (values[column] is not null)
                {
                    worksheet.Cell(rowNumber, column + 1).Value = XLCellValue.FromObject(values[column]);
                }
            }
        }

        static Task<T[]> Read<T>(MemoryStream workbook, HeaderMode headerMode) =>
            new ExcelReader().GetExcelWorksheetAsync<T>(workbook, new ExcelWorksheetReadOptions { HeaderMode = headerMode }).AsTask();

        static async Task AssertReadFails<T>(MemoryStream workbook, HeaderMode headerMode, string messagePattern)
        {
            Func<Task> reading = () => Read<T>(workbook, headerMode);

            (await reading.Should().ThrowAsync<NotSupportedException>()).WithMessage(messagePattern);
        }

        // =====================================================================================================
        // HasHeader: the header must have each column's name at its position
        // =====================================================================================================

        [Fact]
        public async Task GetExcelWorksheetAsync_PlainClassHeaderIgnoringCase_MatchesByDeclarationOrder()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["NAME", "age", "City"], ["Anna", 30, "Roma"], ["Bruno", 41, "Milano"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[]
            {
                new() { Name = "Anna", Age = 30, City = "Roma" },
                new() { Name = "Bruno", Age = 41, City = "Milano" }
            }, options => options.WithStrictOrdering());
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_ExtraColumns_AreIgnoredWhateverTheirHeader()
        {
            // Arrange: two extra columns, one with a duplicated header and one blank
            using MemoryStream workbook = Sheet(["Name", "Age", "City", "Note", "Note", null], ["Anna", 30, "Roma", "x", "y", "z"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[] { new() { Name = "Anna", Age = 30, City = "Roma" } });
        }

        [Theory]
        [InlineData("Name,Unknown,City", 2, "Age", "Unknown")]
        [InlineData("Age,Name,City", 1, "Name", "Age")]
        [InlineData("Name,Age,Town", 3, "City", "Town")]
        [InlineData("Name,,City", 2, "Age", "")]
        public async Task GetExcelWorksheetAsync_PlainClassHeaderMismatch_ThrowsNamingColumn(string header, int column, string expected, string actual)
        {
            // Arrange
            using MemoryStream workbook = Sheet(header.Split(',').Select(h => h.Length == 0 ? null : h).ToArray(), ["Anna", 30, "Roma"]);

            // Act and Assert
            await AssertReadFails<PlainRow>(workbook, HeaderMode.HasHeader, $"*column {column} should be '{expected}'*but its header is '{actual}'*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_FewerColumnsThanClass_ThrowsNamingProperty()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Name", "Age"], ["Anna", 30]);

            // Act and Assert
            await AssertReadFails<PlainRow>(workbook, HeaderMode.HasHeader, "*'City'*has only 2 column(s)*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_HeaderlessSheetWithHasHeader_Throws()
        {
            // Arrange: no header row, so row 1 (data) is taken for the header
            using MemoryStream workbook = Sheet(null, ["Anna", 30, "Roma"]);

            // Act and Assert
            await AssertReadFails<PlainRow>(workbook, HeaderMode.HasHeader, "*column 1 should be 'Name'*but its header is 'Anna'*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_InheritedProperties_MapsBaseClassFirst()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["BaseId", "DerivedName"], [7, "Anna"]);

            // Act
            DerivedPlainRow[] rows = await Read<DerivedPlainRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new DerivedPlainRow[] { new() { BaseId = 7, DerivedName = "Anna" } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_DeclaredNames_MatchesHeaderAndLeavesUnattributedUntouched()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["CODICE", "descrizione"], ["R01", "Reso cliente"]);

            // Act
            NameOnlyRow[] rows = await Read<NameOnlyRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new NameOnlyRow[] { new() { Code = "R01", Description = "Reso cliente", Ignored = null } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_AttributedClassWithoutNames_RequiresPropertyNamesInHeader()
        {
            // Arrange: OrderOnlyRow has no declared name, the columns are named after the properties, sorted by order
            using MemoryStream workbook = Sheet(["First", "Second"], ["a", "b"]);

            // Act
            OrderOnlyRow[] rows = await Read<OrderOnlyRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new OrderOnlyRow[] { new() { First = "a", Second = "b" } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_HeaderInDeclarationOrderNotDeclaredOrder_Throws()
        {
            // Arrange: Second is declared before First but sorts after it
            using MemoryStream workbook = Sheet(["Second", "First"], ["b", "a"]);

            // Act and Assert
            await AssertReadFails<OrderOnlyRow>(workbook, HeaderMode.HasHeader, "*column 1 should be 'First'*but its header is 'Second'*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_DeclaredNamesAndOrders_ReadsInDeclaredOrder()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Prima", "Seconda"], ["a", "b"]);

            // Act
            NameAndOrderRow[] rows = await Read<NameAndOrderRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new NameAndOrderRow[] { new() { First = "a", Second = "b" } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_HeaderInDeclarationOrderWithNamesAndOrders_Throws()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Seconda", "Prima"], ["b", "a"]);

            // Act and Assert
            await AssertReadFails<NameAndOrderRow>(workbook, HeaderMode.HasHeader, "*column 1 should be 'Prima' (property 'First')*but its header is 'Seconda'*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_MixedDeclaredAndFallback_ResolvesPerValue()
        {
            // Arrange: sorted A (index 0), C (order 2), D (index 3), B (order 5)
            using MemoryStream workbook = Sheet(["Alpha", "Gamma", "Delta", "B"], ["a", "c", "d", "b"]);

            // Act
            MixedRow[] rows = await Read<MixedRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().BeEquivalentTo(new MixedRow[] { new() { A = "a", B = "b", C = "c", D = "d" } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_NoColumnLeft_ErrorNamesDeclaredOrder()
        {
            // Arrange: only the first of the two columns is there
            using MemoryStream workbook = Sheet(["Prima"], ["a"]);

            // Act and Assert
            await AssertReadFails<NameAndOrderRow>(workbook, HeaderMode.HasHeader, "*'Second' (Order = 2)*has only 1 column(s)*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_GetOnlyPropertyPlainClass_DoesNotCheckHeaderButKeepsPosition()
        {
            // Arrange: whatever sits at the position of Doubled, Label is still read from the third column
            using MemoryStream workbook = Sheet(["Amount", "anything", "Label"], [5, 99, "five"]);

            // Act
            PlainComputedRow[] rows = await Read<PlainComputedRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Amount = 5, Doubled = 10, Label = "five" });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_TrailingGetOnlyPropertyPlainClass_DoesNotRequireColumn()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Amount", "Label"], [5, "five"]);

            // Act
            PlainTrailingComputedRow[] rows = await Read<PlainTrailingComputedRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Amount = 5, Label = "five", Doubled = 10 });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_GetOnlyPropertyAttributedClass_ChecksHeader()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Amount", "anything"], [5, 99]);

            // Act and Assert
            await AssertReadFails<AttributedComputedRow>(workbook, HeaderMode.HasHeader, "*column 2 should be 'Doubled'*but its header is 'anything'*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_GetOnlyPropertyAttributedClass_RequiresColumn()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Amount"], [5]);

            // Act and Assert
            await AssertReadFails<AttributedComputedRow>(workbook, HeaderMode.HasHeader, "*'Doubled'*has only 1 column(s)*");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_GetOnlyAttributedProperty_ReadsColumnWithoutAssigning()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["Amount", "Doubled"], [5, 999]);

            // Act
            AttributedComputedRow[] rows = await Read<AttributedComputedRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().ContainSingle().Which.Doubled.Should().Be(10, because: "the class computes it, the cell is ignored");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_AttributedBasePropertyHiddenWithNew_ReadsDerivedProperty()
        {
            // Arrange: the base property is attributed but hidden, so the derived X is the only one that is a column
            using MemoryStream workbook = Sheet(["X"], ["a"]);

            // Act
            ShadowingDerivedRow[] rows = await Read<ShadowingDerivedRow>(workbook, HeaderMode.HasHeader);

            // Assert
            rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { X = "a", Computed = "a!" });
        }

        // =====================================================================================================
        // SkipHeader / NoHeader: the layout is trusted, columns are read by position
        // =====================================================================================================

        /// <summary>
        /// A sheet laid out for the positional modes: SkipHeader gets a header row whose text must be ignored, NoHeader gets none.
        /// </summary>
        static MemoryStream PositionalSheet(HeaderMode headerMode, params object?[][] rows) =>
            headerMode == HeaderMode.SkipHeader
                ? Sheet(["ignored", "ignored", "ignored", "ignored"], rows)
                : Sheet(null, rows);

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_PlainClass_ReadsByDeclarationOrder(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = PositionalSheet(headerMode, ["Anna", 30, "Roma"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[] { new() { Name = "Anna", Age = 30, City = "Roma" } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_DeclaredNames_ReadsByDeclarationOrderAndLeavesUnattributedUntouched(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = PositionalSheet(headerMode, ["R01", "Reso cliente"]);

            // Act
            NameOnlyRow[] rows = await Read<NameOnlyRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new NameOnlyRow[] { new() { Code = "R01", Description = "Reso cliente", Ignored = null } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_OrderOnlyClass_SortsByDeclaredOrder(HeaderMode headerMode)
        {
            // Arrange: First sorts before Second although it is declared after it
            using MemoryStream workbook = PositionalSheet(headerMode, ["a", "b"]);

            // Act
            OrderOnlyRow[] rows = await Read<OrderOnlyRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new OrderOnlyRow[] { new() { First = "a", Second = "b" } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_NamesAndOrders_SortsByDeclaredOrder(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = PositionalSheet(headerMode, ["a", "b"]);

            // Act
            NameAndOrderRow[] rows = await Read<NameAndOrderRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new NameAndOrderRow[] { new() { First = "a", Second = "b" } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_MixedClass_SortsByResolvedOrders(HeaderMode headerMode)
        {
            // Arrange: sorted A, C, D, B
            using MemoryStream workbook = PositionalSheet(headerMode, ["a", "c", "d", "b"]);

            // Act
            MixedRow[] rows = await Read<MixedRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new MixedRow[] { new() { A = "a", B = "b", C = "c", D = "d" } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_ExtraColumns_AreIgnored(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = PositionalSheet(headerMode, ["Anna", 30, "Roma", "extra", "more"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[] { new() { Name = "Anna", Age = 30, City = "Roma" } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_MorePropertiesThanColumns_ReadsMissingCellsAsEmpty(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = headerMode == HeaderMode.SkipHeader
                ? Sheet(["x", "y"], ["Anna", 30])
                : Sheet(null, ["Anna", 30]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[] { new() { Name = "Anna", Age = 30, City = null } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_NarrowerSheetThanAttributedClass_ReadsMissingCellsAsEmpty(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = headerMode == HeaderMode.SkipHeader
                ? Sheet(["x"], ["a"])
                : Sheet(null, ["a"]);

            // Act
            NameAndOrderRow[] rows = await Read<NameAndOrderRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new NameAndOrderRow[] { new() { First = "a", Second = null } });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_MiddleGetOnlyProperty_LeavesColumnUnreadWithoutShifting(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = PositionalSheet(headerMode, [5, 99, "five"]);

            // Act
            PlainComputedRow[] rows = await Read<PlainComputedRow>(workbook, headerMode);

            // Assert
            rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Amount = 5, Doubled = 10, Label = "five" });
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_TrailingGetOnlyProperty_DoesNotRequireColumn(HeaderMode headerMode)
        {
            // Arrange: both classes have a get-only property last and the sheet stops before it
            using MemoryStream plainSheet = PositionalSheet(headerMode, [5, "five"]);
            using MemoryStream attributedSheet = headerMode == HeaderMode.SkipHeader ? Sheet(["x"], [5]) : Sheet(null, [5]);

            // Act
            PlainTrailingComputedRow[] plain = await Read<PlainTrailingComputedRow>(plainSheet, headerMode);
            AttributedComputedRow[] attributed = await Read<AttributedComputedRow>(attributedSheet, headerMode);

            // Assert
            plain.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Amount = 5, Label = "five", Doubled = 10 });
            attributed.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Amount = 5, Doubled = 10 });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_PropertyWithoutPublicGetter_IsStillAssigned()
        {
            // Arrange
            using MemoryStream privateGetterSheet = Sheet(["Visible", "Secret"], [1, 2]);
            using MemoryStream setOnlySheet = Sheet(["Visible", "Secret"], [3, 4]);

            // Act
            PrivateGetterRow[] privateGetter = await Read<PrivateGetterRow>(privateGetterSheet, HeaderMode.HasHeader);
            SetOnlyRow[] setOnly = await Read<SetOnlyRow>(setOnlySheet, HeaderMode.HasHeader);

            // Assert
            privateGetter.Should().ContainSingle().Which.ReadSecret().Should().Be(2);
            setOnly.Should().ContainSingle().Which.ReadSecret().Should().Be(4);
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_SkipHeader_DropsFirstRowEvenWhenData()
        {
            // Arrange: a headerless sheet, the caller chose SkipHeader anyway
            using MemoryStream workbook = Sheet(null, ["Anna", 30, "Roma"], ["Bruno", 41, "Milano"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, HeaderMode.SkipHeader);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[] { new() { Name = "Bruno", Age = 41, City = "Milano" } });
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_NoHeader_ReadsFirstRowAsData()
        {
            // Arrange
            using MemoryStream workbook = Sheet(null, ["Anna", 30, "Roma"], ["Bruno", 41, "Milano"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, HeaderMode.NoHeader);

            // Assert
            rows.Select(r => r.Name).Should().Equal("Anna", "Bruno");
        }

        [Fact]
        public async Task GetExcelWorksheetAsync_NoHeaderOnSheetWithHeader_ReturnsHeaderAsData()
        {
            // Arrange: the caller's mistake is not detected, unconvertible cells fall back to the type default
            using MemoryStream workbook = Sheet(["Name", "Age", "City"], ["Anna", 30, "Roma"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, HeaderMode.NoHeader);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[]
            {
                new() { Name = "Name", Age = 0, City = "City" },
                new() { Name = "Anna", Age = 30, City = "Roma" }
            }, options => options.WithStrictOrdering());
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_FirstRowShorterThanTheOthers_ReadsMissingCellsAsEmpty(HeaderMode headerMode)
        {
            // Arrange: SkipHeader gets a one-cell title above the rows
            using MemoryStream workbook = headerMode == HeaderMode.SkipHeader
                ? Sheet(["Title"], ["Anna"], ["Bruno", 41, "Milano"])
                : Sheet(null, ["Anna"], ["Bruno", 41, "Milano"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[]
            {
                new() { Name = "Anna", Age = 0, City = null },
                new() { Name = "Bruno", Age = 41, City = "Milano" }
            }, options => options.WithStrictOrdering());
        }

        [Theory]
        [InlineData(HeaderMode.SkipHeader)]
        [InlineData(HeaderMode.NoHeader)]
        public async Task GetExcelWorksheetAsync_BlankFirstRow_ReadsEveryFollowingRow(HeaderMode headerMode)
        {
            // Arrange
            using MemoryStream workbook = Sheet([], ["Anna", 30, "Roma"], ["Bruno", 41, "Milano"]);

            // Act
            PlainRow[] rows = await Read<PlainRow>(workbook, headerMode);

            // Assert
            rows.Should().BeEquivalentTo(new PlainRow[]
            {
                new() { Name = "Anna", Age = 30, City = "Roma" },
                new() { Name = "Bruno", Age = 41, City = "Milano" }
            }, options => options.WithStrictOrdering());
        }

        // =====================================================================================================
        // An invalid layout fails the read; the rules themselves are in ExcelFieldLayoutShould
        // =====================================================================================================

        [Fact]
        public async Task GetExcelWorksheetAsync_InvalidLayout_Throws()
        {
            // Arrange
            using MemoryStream workbook = Sheet(["a", "b"], ["x", "y"]);

            // Act and Assert
            await AssertReadFails<DuplicateOrderRow>(workbook, HeaderMode.HasHeader, "*'A'*'B'*Order = 1*");
        }

        // ---- fixtures ----

#nullable disable

        class PlainRow
        {
            public string Name { get; set; }
            public int Age { get; set; }
            public string City { get; set; }
        }

        class BasePlainRow
        {
            public int BaseId { get; set; }
        }

        class DerivedPlainRow : BasePlainRow
        {
            public string DerivedName { get; set; }
        }

        class PlainComputedRow
        {
            public int Amount { get; set; }
            public int Doubled => Amount * 2;
            public string Label { get; set; }
        }

        class PlainTrailingComputedRow
        {
            public int Amount { get; set; }
            public string Label { get; set; }
            public int Doubled => Amount * 2;
        }

        class NameOnlyRow
        {
            [ExcelField("Codice")]
            public string Code { get; set; }

            [ExcelField("Descrizione")]
            public string Description { get; set; }

            public string Ignored { get; set; }
        }

        class OrderOnlyRow
        {
            [ExcelField(20)]
            public string Second { get; set; }

            [ExcelField(10)]
            public string First { get; set; }
        }

        class NameAndOrderRow
        {
            [ExcelField("Seconda", Order = 2)]
            public string Second { get; set; }

            [ExcelField("Prima", Order = 1)]
            public string First { get; set; }
        }

        class MixedRow
        {
            [ExcelField("Alpha")]
            public string A { get; set; }

            [ExcelField(5)]
            public string B { get; set; }

            [ExcelField("Gamma", Order = 2)]
            public string C { get; set; }

            [ExcelField("Delta")]
            public string D { get; set; }
        }

        class AttributedComputedRow
        {
            [ExcelField("Amount")]
            public int Amount { get; set; }

            [ExcelField("Doubled")]
            public int Doubled => Amount * 2;
        }

        class DuplicateOrderRow
        {
            [ExcelField(1)]
            public string A { get; set; }

            [ExcelField(1)]
            public string B { get; set; }
        }

        class ShadowedBaseRow
        {
            [ExcelField("Zed")]
            public int X { get; set; }
        }

        class ShadowingDerivedRow : ShadowedBaseRow
        {
            public new string X { get; set; }

            public string Computed => X + "!";
        }
    }
}
