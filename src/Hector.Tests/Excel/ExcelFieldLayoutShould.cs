using FluentAssertions;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelFieldLayoutShould
    {
        // ---- which properties are columns ----

        [Fact]
        public void MakeEveryPropertyAColumnWhenNoneIsAttributed()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Zeta", "Alpha", "Computed");
        }

        [Fact]
        public void PutBaseClassPropertiesBeforeTheDerivedClassOnes()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<DerivedPlainRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("BaseId", "DerivedName");
        }

        [Fact]
        public void KeepOnlyTheAttributedPropertiesWhenAtLeastOneIsAttributed()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().NotContain(nameof(MixedRow.NotAttributed));
            columns.Should().HaveCount(4);
        }

        [Fact]
        public void KeepGetOnlyPropertiesAsColumns()
        {
            // Act
            ExcelColumn[] plain = ExcelFieldLayout.Resolve<PlainRow>();
            ExcelColumn[] attributed = ExcelFieldLayout.Resolve<GetOnlyAttributedRow>();

            // Assert
            plain.Select(c => c.Property.Name).Should().Contain(nameof(PlainRow.Computed));
            attributed.Select(c => c.Property.Name).Should().Equal("Amount", "Doubled");
        }

        // ---- name resolution ----

        [Fact]
        public void NameEveryColumnAfterItsPropertyWhenNoneIsAttributed()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainRow>();

            // Assert
            columns.Select(c => c.ColumnName).Should().Equal("Zeta", "Alpha", "Computed");
        }

        [Fact]
        public void UseTheDeclaredColumnNameAndFallBackToThePropertyNameWhenTheAttributeHasOnlyAnOrder()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert: sorted by order, see SortColumnsByTheirResolvedOrder
            columns.Select(c => c.ColumnName).Should().Equal("Alpha", "Gamma", "Delta", "B");
        }

        // ---- order resolution ----

        [Fact]
        public void UseTheDeclarationIndexAsOrderWhenNoneIsAttributed()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainRow>();

            // Assert
            columns.Select(c => c.SortOrder).Should().Equal(0, 1, 2);
            columns.Should().OnlyContain(c => c.Order == null);
        }

        [Fact]
        public void UseTheDeclaredOrderAndFallBackToTheDeclarationIndexAmongTheColumns()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert: A has no order (index 0), B declares 5, C declares 2, D has no order (index 3, the unattributed property is not counted)
            columns.ToDictionary(c => c.Property.Name, c => c.SortOrder).Should().Equal(new Dictionary<string, int>
            {
                ["A"] = 0,
                ["B"] = 5,
                ["C"] = 2,
                ["D"] = 3
            });
            columns.ToDictionary(c => c.Property.Name, c => c.Order).Should().Equal(new Dictionary<string, ushort?>
            {
                ["A"] = null,
                ["B"] = 5,
                ["C"] = 2,
                ["D"] = null
            });
        }

        [Fact]
        public void SortColumnsByTheirResolvedOrder()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("A", "C", "D", "B");
        }

        [Fact]
        public void TreatOrderAsASortKeyAndLeaveNoGapForSparseValues()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<SparseOrderRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Low", "High");
        }

        // ---- validation ----

        [Fact]
        public void ThrowWhenTwoPropertiesDeclareTheSameOrder()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateOrderRow>();

            // Assert
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 1*");
        }

        [Fact]
        public void ThrowWhenADeclaredOrderCollidesWithADeclarationIndex()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<OrderCollidingWithIndexRow>();

            // Assert: A has no order so its index is 0, B declares 0
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 0*");
        }

        [Fact]
        public void ThrowWhenADeclarationIndexCollidesWithAnEarlierDeclaredOrder()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<IndexCollidingWithOrderRow>();

            // Assert: A declares 1, B has no order so its index is 1
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 1*");
        }

        [Fact]
        public void ThrowWhenTwoPropertiesMapToTheSameColumnNameIgnoringCase()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateNameRow>();

            // Assert
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*column 'same'*");
        }

        [Fact]
        public void ThrowWhenADeclaredNameCollidesWithAnotherPropertyNameUsedAsFallback()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<NameCollidingWithFallbackRow>();

            // Assert: A falls back to "A", B declares "a"
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*column 'a'*");
        }

        // ---- exclusion ----

        [Fact]
        public void ExcludePropertiesByPropertyNameNotByColumnName()
        {
            // Act
            ExcelColumn[] byPropertyName = ExcelFieldLayout.Resolve<MixedRow>([nameof(MixedRow.B)]);
            ExcelColumn[] byColumnName = ExcelFieldLayout.Resolve<MixedRow>(["Alpha"]);

            // Assert
            byPropertyName.Select(c => c.Property.Name).Should().Equal("A", "C", "D");
            byColumnName.Should().HaveCount(4);
        }

        [Fact]
        public void ExcludePropertiesIgnoringCase()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>(["b"]);

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("A", "C", "D");
        }

        [Fact]
        public void KeepTheOrdersOfTheOtherPropertiesWhenOneIsExcluded()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedRow>([nameof(MixedRow.A)]);

            // Assert: D keeps its index 3 although A is gone
            columns.Select(c => c.SortOrder).Should().Equal(2, 3, 5);
        }

        [Fact]
        public void StillThrowOnACollisionWhenTheExcludedPropertyIsInvolved()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateOrderRow>([nameof(DuplicateOrderRow.B)]);

            // Assert: validation runs before exclusion
            resolving.Should().Throw<NotSupportedException>();
        }

        // ---- fixtures ----

#nullable disable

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
