using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Hector.Excel;

namespace Hector.Excel.Tests
{
    public class ExcelFieldLayoutShould
    {
        // ---- which properties are columns ----

        [Fact]
        public void Resolve_NoAttributes_MakesEveryPropertyAColumn()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Zeta", "Alpha", "Computed");
        }

        [Fact]
        public void Resolve_InheritedProperties_PutsBaseClassFirst()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<DerivedPlainRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("BaseId", "DerivedName");
        }

        [Fact]
        public void Resolve_InheritedInterfaceProperties_PutsBaseInterfaceFirst()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<IDerivedPlainRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("BaseId", "DerivedName");
        }

        [Fact]
        public void Resolve_AttributeOnlyOnBaseInterface_KeepsOnlyAttributedProperties()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<IDerivedFromAttributedRow>();

            // Assert
            columns.Select(c => c.ColumnName).Should().Equal("Identifier");
        }

        [Fact]
        public void Resolve_SomeAttributed_KeepsOnlyAttributedProperties()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("A", "C", "D", "B");
        }

        [Fact]
        public void Resolve_GetOnlyPropertyPlainClass_KeepsItAsColumn()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Zeta", "Alpha", "Computed");
        }

        [Fact]
        public void Resolve_GetOnlyPropertyAttributedClass_KeepsItAsColumn()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<GetOnlyAttributedRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Amount", "Doubled");
        }

        // ---- name resolution ----

        [Fact]
        public void Resolve_NoAttributes_NamesColumnsAfterProperties()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainRow>();

            // Assert
            columns.Select(c => c.ColumnName).Should().Equal("Zeta", "Alpha", "Computed");
        }

        [Fact]
        public void Resolve_AttributeWithOnlyOrder_FallsBackToPropertyName()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert: sorted by order, see SortColumnsByTheirResolvedOrder
            columns.Select(c => c.ColumnName).Should().Equal("Alpha", "Gamma", "Delta", "B");
        }

        [Fact]
        public void Resolve_BlankName_FallsBackToPropertyName()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<BlankNameRow>();

            // Assert
            columns.Select(c => c.ColumnName).Should().Equal("Empty", "Blank", "BlankWithOrder");
        }

        // ---- order resolution ----

        [Fact]
        public void Resolve_MixedOrders_FallsBackToDeclarationIndex()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert: A has no order (index 0), B declares 5, C declares 2, D has no order (index 3, the unattributed property is not counted)
            columns.Select(c => c.Property.Name).Should().Equal("A", "C", "D", "B");
        }

        [Fact]
        public void Resolve_SparseOrders_TreatsOrderAsSortKeyWithoutGaps()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<SparseOrderRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Low", "High");
        }

        // ---- validation ----

        [Fact]
        public void Resolve_DuplicateOrder_Throws()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateOrderRow>();

            // Assert
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 1*");
        }

        [Fact]
        public void Resolve_OrderCollidesWithDeclarationIndex_Throws()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<OrderCollidingWithIndexRow>();

            // Assert: A has no order so its index is 0, B declares 0
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 0*");
        }

        [Fact]
        public void Resolve_DeclarationIndexCollidesWithEarlierOrder_Throws()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<IndexCollidingWithOrderRow>();

            // Assert: A declares 1, B has no order so its index is 1
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 1*");
        }

        [Fact]
        public void Resolve_DuplicateColumnNameIgnoringCase_Throws()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateNameRow>();

            // Assert
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*column 'same'*");
        }

        [Fact]
        public void Resolve_NameCollidesWithFallbackPropertyName_Throws()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<NameCollidingWithFallbackRow>();

            // Assert: A falls back to "A", B declares "a"
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*column 'a'*");
        }

        // ---- exclusion ----

        [Fact]
        public void Resolve_Exclusion_MatchesPropertyNameNotColumnName()
        {
            // Act
            ExcelColumn[] byPropertyName = ExcelFieldLayout.Resolve<MixedRow>([nameof(MixedRow.B)]);
            ExcelColumn[] byColumnName = ExcelFieldLayout.Resolve<MixedRow>(["Alpha"]);

            // Assert
            byPropertyName.Select(c => c.Property.Name).Should().Equal("A", "C", "D");
            byColumnName.Should().HaveCount(4);
        }

        [Fact]
        public void Resolve_Exclusion_IgnoresCase()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>(["b"]);

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("A", "C", "D");
        }

        [Fact]
        public void Resolve_ExcludedProperty_KeepsOrdersOfOthers()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>([nameof(MixedRow.A)]);

            // Assert: D keeps its index 3 although A is gone, so it stays between C (2) and B (5)
            columns.Select(c => c.Property.Name).Should().Equal("C", "D", "B");
        }

        [Fact]
        public void Resolve_CollisionInvolvingExcludedProperty_Throws()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateOrderRow>([nameof(DuplicateOrderRow.B)]);

            // Assert: validation runs before exclusion
            resolving.Should().Throw<NotSupportedException>();
        }

        // ---- fixtures ----

#nullable disable

        interface IBasePlainRow
        {
            int BaseId { get; }
        }

        interface IDerivedPlainRow : IBasePlainRow
        {
            string DerivedName { get; }
        }

        interface IAttributedRow
        {
            [ExcelField("Identifier")]
            int Id { get; }
        }

        interface IDerivedFromAttributedRow : IAttributedRow
        {
            string Ignored { get; }
        }

        class PlainRow
        {
            public string Zeta { get; set; }
            public string Alpha { get; set; }
            public int Computed => 1;
        }

        class BasePlainRow
        {
            public int BaseId { get; set; }
        }

        class DerivedPlainRow : BasePlainRow
        {
            public string DerivedName { get; set; }
        }

        class MixedRow
        {
            [ExcelField("Alpha")]
            public string A { get; set; }

            [ExcelField(5)]
            public string B { get; set; }

            public string NotAttributed { get; set; }

            [ExcelField("Gamma", Order = 2)]
            public string C { get; set; }

            [ExcelField("Delta")]
            public string D { get; set; }
        }

        class BlankNameRow
        {
            [ExcelField("")]
            public string Empty { get; set; }

            [ExcelField(" ")]
            public string Blank { get; set; }

            [ExcelField(" ", 3)]
            public string BlankWithOrder { get; set; }
        }

        class GetOnlyAttributedRow
        {
            [ExcelField("Amount")]
            public int Amount { get; set; }

            [ExcelField("Doubled")]
            public int Doubled => Amount * 2;
        }

        class SparseOrderRow
        {
            [ExcelField(400)]
            public string High { get; set; }

            [ExcelField(10)]
            public string Low { get; set; }
        }

        class DuplicateOrderRow
        {
            [ExcelField(1)]
            public string A { get; set; }

            [ExcelField(1)]
            public string B { get; set; }
        }

        class OrderCollidingWithIndexRow
        {
            [ExcelField("A")]
            public string A { get; set; }

            [ExcelField("B", Order = 0)]
            public string B { get; set; }
        }

        class IndexCollidingWithOrderRow
        {
            [ExcelField("A", Order = 1)]
            public string A { get; set; }

            [ExcelField("B")]
            public string B { get; set; }
        }

        class DuplicateNameRow
        {
            [ExcelField("Same")]
            public string A { get; set; }

            [ExcelField("same")]
            public string B { get; set; }
        }

        class NameCollidingWithFallbackRow
        {
            [ExcelField(1)]
            public string A { get; set; }

            [ExcelField("a", Order = 2)]
            public string B { get; set; }
        }
    }
}
