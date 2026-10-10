using FluentAssertions;
using Hector.Excel;

namespace Hector.Tests.Excel
{
    public class ExcelFieldLayoutShould
    {
        [Fact]
        public void ListEveryPropertyInDeclarationOrderWhenNoneIsAttributed()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<PlainLayoutRow>();

            // Assert
            columns.Select(c => c.ColumnName).Should().Equal("B", "A");
        }

        [Fact]
        public void KeepOnlyAttributedPropertiesSortedByOrderWithUnorderedOnesLast()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedLayoutRow>();

            // Assert
            columns.Select(c => c.Property.Name).Should().Equal("Second", "First", "NameOnlyA", "NameOnlyB");
        }

        [Fact]
        public void UseTheColumnNameWhenGivenAndThePropertyNameOtherwise()
        {
            // Act
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<MixedLayoutRow>();

            // Assert
            columns.Select(c => c.ColumnName).Should().Equal("Second", "Primo", "NameOnlyA", "Nome B");
        }

        [Fact]
        public void ExcludePropertiesByPropertyNameNotByColumnName()
        {
            // Act
            ExcelColumn[] byPropertyName = ExcelFieldLayout.Resolve<MixedLayoutRow>([nameof(MixedLayoutRow.First)]);
            ExcelColumn[] byColumnName = ExcelFieldLayout.Resolve<MixedLayoutRow>(["Primo"]);

            // Assert
            byPropertyName.Select(c => c.Property.Name).Should().NotContain("First");
            byColumnName.Should().HaveCount(4);
        }

        [Fact]
        public void ThrowWhenTwoPropertiesDeclareTheSameOrder()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateOrderLayoutRow>();

            // Assert
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*Order = 1*");
        }

        [Fact]
        public void ThrowWhenTwoPropertiesMapToTheSameColumnNameIgnoringCase()
        {
            // Act
            Action resolving = () => ExcelFieldLayout.Resolve<DuplicateNameLayoutRow>();

            // Assert
            resolving.Should().Throw<NotSupportedException>().WithMessage("*'A'*'B'*column 'same'*");
        }
    }

#nullable disable

    public class PlainLayoutRow
    {
        public string B { get; set; }
        public string A { get; set; }
    }

    public class MixedLayoutRow
    {
        [ExcelField("Primo", Order = 5)]
        public string First { get; set; }

        [ExcelField(2)]
        public string Second { get; set; }

        [ExcelField("NameOnlyA")]
        public string NameOnlyA { get; set; }

        [ExcelField("Nome B")]
        public string NameOnlyB { get; set; }

        public string NotAttributed { get; set; }
    }

    public class DuplicateOrderLayoutRow
    {
        [ExcelField(1)]
        public string A { get; set; }

        [ExcelField(1)]
        public string B { get; set; }
    }

    public class DuplicateNameLayoutRow
    {
        [ExcelField("Same")]
        public string A { get; set; }

        [ExcelField("same")]
        public string B { get; set; }
    }
}
