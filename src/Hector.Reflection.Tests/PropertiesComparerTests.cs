using System;
using System.Collections.Generic;
using FluentAssertions;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class PropertiesComparerTests
    {
        private class Basic
        {
            public int Id { get; set; }
            public string? Name { get; set; }
        }

        private class BasicWithExtra
        {
            public int Id { get; set; }
            public string? Name { get; set; }
            public string? Extra { get; set; }
        }

        private class NullableCount
        {
            public int? Count { get; set; }
        }

        private class PlainCount
        {
            public int Count { get; set; }
        }

        private class TextCount
        {
            public string? Count { get; set; }
        }

        private class PlainLongCount
        {
            public long Count { get; set; }
        }

        private class NullableLongCount
        {
            public long? Count { get; set; }
        }

        private class BaseValue
        {
        }

        private class DerivedValue : BaseValue
        {
        }

        private class InterfaceHolder
        {
            public IList<int>? Value { get; set; }
        }

        private class BaseClassHolder
        {
            public BaseValue? Value { get; set; }
        }

        private class ObjectHolder
        {
            public object? Value { get; set; }
        }

        private class BasicDerived : Basic
        {
            public int Rank { get; set; }
        }

        private interface IFoo
        {
            int X { get; }
        }

        private interface IBaseFoo
        {
            int X { get; }
        }

        private interface IDerivedFoo : IBaseFoo
        {
        }

        public interface IPublicFoo
        {
            int X { get; }
        }

        private class FooExp(int x) : IFoo
        {
            int IFoo.X => x;
        }

        private class DerivedFooExp(int x) : IDerivedFoo
        {
            int IBaseFoo.X => x;
        }

        private class PublicFooExp(int x) : IPublicFoo
        {
            int IPublicFoo.X => x;
        }

        private class FooWithExtra(int x, int extra) : IFoo
        {
            public int Extra { get; } = extra;

            int IFoo.X => x;
        }

        private static readonly DateTime SampleDate = new(2024, 5, 17);

        [Fact]
        public void CompareProperties_SameValues_ReturnsTrue()
        {
            Entity obj = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };
            Entity2 obj2 = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_DifferentValues_ReturnsFalse()
        {
            Entity obj = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };
            Entity2 obj2 = new() { Dosage = 50, Drug = "Drug A", Diagnosis = "Problem Z", Date = SampleDate };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_NullPropertyOnOneSide_ReturnsFalse()
        {
            Entity obj = new() { Dosage = 50, Drug = "Drug Z" };
            Entity2 obj2 = new() { Dosage = 50, Drug = null };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_NullPropertyOnBothSides_ReturnsTrue()
        {
            Entity obj = new() { Dosage = 50, Drug = null };
            Entity2 obj2 = new() { Dosage = 50, Drug = null };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_DifferentPropertyTypes_ReturnsFalse()
        {
            PlainCount obj = new() { Count = 5 };
            TextCount obj2 = new() { Count = "5" };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_FirstNull_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<Basic, Basic>(null!, new Basic()).Should().BeFalse();

        [Fact]
        public void CompareProperties_SecondNull_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<Basic, Basic>(new Basic(), null!).Should().BeFalse();

        [Fact]
        public void CompareProperties_BothNull_ReturnsTrue() =>
            PropertiesComparer.CompareProperties<Basic, Basic>(null!, null!).Should().BeTrue();

        [Fact]
        public void CompareProperties_OrderedPropertiesWithSameValues_ReturnsTrue()
        {
            Basic obj = new() { Id = 1, Name = "a" };
            Basic obj2 = new() { Id = 1, Name = "a" };

            PropertiesComparer.CompareProperties(obj, obj2, [nameof(Basic.Id)]).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_DifferenceOutsideOrderedProperties_IsIgnored()
        {
            Basic obj = new() { Id = 1, Name = "a" };
            Basic obj2 = new() { Id = 1, Name = "b" };

            PropertiesComparer.CompareProperties(obj, obj2, [nameof(Basic.Id)]).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_DifferenceInsideOrderedProperties_ReturnsFalse()
        {
            Basic obj = new() { Id = 1, Name = "a" };
            Basic obj2 = new() { Id = 1, Name = "b" };

            PropertiesComparer.CompareProperties(obj, obj2, [nameof(Basic.Id), nameof(Basic.Name)]).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_NullableAgainstPlainWithUnderlyingTypes_ComparesValues()
        {
            NullableCount obj = new() { Count = 5 };
            PlainCount obj2 = new() { Count = 5 };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeTrue();
            PropertiesComparer.CompareProperties(obj2, obj).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_NullableAgainstPlainWithUnderlyingTypes_ReturnsFalseForDifferentValues()
        {
            NullableCount obj = new() { Count = 5 };
            PlainCount obj2 = new() { Count = 6 };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_NullableAgainstPlainWithoutUnderlyingTypes_ReturnsFalse()
        {
            NullableCount obj = new() { Count = 5 };
            PlainCount obj2 = new() { Count = 5 };

            PropertiesComparer.CompareProperties(obj, obj2, useUnderlyingTypeForNullables: false).Should().BeFalse();
            PropertiesComparer.CompareProperties(obj2, obj, useUnderlyingTypeForNullables: false).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_IntAgainstLongWithoutUnderlyingTypes_ReturnsFalse()
        {
            PropertiesComparer.CompareProperties(new PlainCount(), new PlainLongCount(), useUnderlyingTypeForNullables: false).Should().BeFalse();
            PropertiesComparer.CompareProperties(new NullableCount(), new NullableLongCount(), useUnderlyingTypeForNullables: false).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_SameNullableTypeWithoutUnderlyingTypes_ComparesValues()
        {
            NullableCount obj = new() { Count = 5 };
            NullableCount obj2 = new() { Count = 5 };

            PropertiesComparer.CompareProperties(obj, obj2, useUnderlyingTypeForNullables: false).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_ExtraPropertyOnFirstType_ReturnsFalse()
        {
            BasicWithExtra obj = new() { Id = 1, Name = "a" };
            Basic obj2 = new() { Id = 1, Name = "a" };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_ExtraPropertyOnSecondType_ReturnsFalse()
        {
            Basic obj = new() { Id = 1, Name = "a" };
            BasicWithExtra obj2 = new() { Id = 1, Name = "a" };

            PropertiesComparer.CompareProperties(obj, obj2).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_ExtraPropertyNotInOrderedProperties_ComparesListedOnly()
        {
            Basic obj = new() { Id = 1, Name = "a" };
            BasicWithExtra obj2 = new() { Id = 1, Name = "a", Extra = "x" };

            PropertiesComparer.CompareProperties(obj, obj2, [nameof(Basic.Id), nameof(Basic.Name)]).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_OrderedPropertyMissingOnFirstType_ThrowsArgumentException()
        {
            Basic obj = new();
            BasicWithExtra obj2 = new();

            Action act = () => PropertiesComparer.CompareProperties(obj, obj2, [nameof(BasicWithExtra.Extra)]);

            act.Should().Throw<ArgumentException>().WithMessage("*Extra*");
        }

        [Fact]
        public void CompareProperties_OrderedPropertyMissingOnSecondType_ThrowsArgumentException()
        {
            BasicWithExtra obj = new();
            Basic obj2 = new();

            Action act = () => PropertiesComparer.CompareProperties(obj, obj2, [nameof(BasicWithExtra.Extra)]);

            act.Should().Throw<ArgumentException>().WithMessage("*Extra*");
        }

        [Fact]
        public void CompareProperties_InterfacePropertyWithSameInstance_ReturnsTrue()
        {
            List<int> value = [1];

            PropertiesComparer.CompareProperties(new InterfaceHolder { Value = value }, new InterfaceHolder { Value = value }).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_InterfacePropertyWithDifferentInstances_ReturnsFalse() =>
            PropertiesComparer.CompareProperties(new InterfaceHolder { Value = [1] }, new InterfaceHolder { Value = [2] }).Should().BeFalse();

        [Fact]
        public void CompareProperties_BaseClassPropertyWithSameDerivedInstance_ReturnsTrue()
        {
            DerivedValue value = new();

            PropertiesComparer.CompareProperties(new BaseClassHolder { Value = value }, new BaseClassHolder { Value = value }).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_BaseClassPropertyWithDifferentDerivedInstances_ReturnsFalse() =>
            PropertiesComparer.CompareProperties(new BaseClassHolder { Value = new DerivedValue() }, new BaseClassHolder { Value = new DerivedValue() }).Should().BeFalse();

        [Fact]
        public void CompareProperties_ObjectPropertyWithEqualValues_ReturnsTrue()
        {
            Guid value = new("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10");

            PropertiesComparer.CompareProperties(new ObjectHolder { Value = value }, new ObjectHolder { Value = value }).Should().BeTrue();
        }

        [Fact]
        public void CompareProperties_ObjectPropertyWithDifferentValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties(new ObjectHolder { Value = Guid.Empty }, new ObjectHolder { Value = new Guid("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10") }).Should().BeFalse();

        [Fact]
        public void CompareProperties_TypedAsObjectWithEqualValues_ReturnsTrue() =>
            PropertiesComparer.CompareProperties<object, object>(new Basic { Id = 1 }, new Basic { Id = 1 }).Should().BeTrue();

        [Fact]
        public void CompareProperties_TypedAsObjectWithDifferentValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<object, object>(new Basic { Id = 1 }, new Basic { Id = 2 }).Should().BeFalse();

        public static TheoryData<object, object> EqualSimpleValues => new()
        {
            { 1, 1 },
            { "ab", "ab" },
            { 1.0m, 1.00m },
            { new Guid("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10"), new Guid("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10") }
        };

        [Theory]
        [MemberData(nameof(EqualSimpleValues))]
        public void CompareProperties_EqualSimpleValues_ReturnsTrue(object x, object y) =>
            PropertiesComparer.CompareProperties(x, y).Should().BeTrue();

        public static TheoryData<object, object> DifferentSimpleValues => new()
        {
            { 1, 2 },
            { 1, 1L },
            { true, false },
            { "ab", "cd" },
            { 1.5m, 2.5m },
            { DayOfWeek.Monday, DayOfWeek.Friday },
            { new Guid("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10"), new Guid("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a11") }
        };

        [Theory]
        [MemberData(nameof(DifferentSimpleValues))]
        public void CompareProperties_DifferentSimpleValues_ReturnsFalse(object x, object y) =>
            PropertiesComparer.CompareProperties(x, y).Should().BeFalse();

        [Fact]
        public void CompareProperties_SimpleValuesWithOrderedProperties_ComparesListedOnly() =>
            PropertiesComparer.CompareProperties("ab", "cd", [nameof(string.Length)]).Should().BeTrue();

        [Fact]
        public void CompareProperties_TypedAsBaseClassWithEqualValues_ReturnsTrue() =>
            PropertiesComparer.CompareProperties<Basic, Basic>(new BasicDerived { Id = 1, Rank = 1 }, new BasicDerived { Id = 1, Rank = 1 }).Should().BeTrue();

        [Fact]
        public void CompareProperties_TypedAsBaseClassWithDifferentDerivedValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<Basic, Basic>(new BasicDerived { Id = 1, Rank = 1 }, new BasicDerived { Id = 1, Rank = 2 }).Should().BeFalse();

        [Fact]
        public void CompareProperties_TypedAsBaseClassAgainstDerivedInstance_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<Basic, Basic>(new Basic { Id = 1 }, new BasicDerived { Id = 1 }).Should().BeFalse();

        [Fact]
        public void CompareProperties_OrderedPropertyOnRuntimeTypeOnly_ComparesValues()
        {
            Basic obj = new BasicDerived { Rank = 1 };
            Basic obj2 = new BasicDerived { Rank = 2 };

            PropertiesComparer.CompareProperties(obj, obj2, [nameof(BasicDerived.Rank)]).Should().BeFalse();
        }

        [Fact]
        public void CompareProperties_OrderedPropertyMissingOnRuntimeType_ThrowsArgumentException()
        {
            Action act = () => PropertiesComparer.CompareProperties<object, object>(new BasicDerived(), new Basic(), [nameof(BasicDerived.Rank)]);

            act.Should().Throw<ArgumentException>().WithMessage($"*Rank*{nameof(Basic)}*");
        }

        [Theory]
        [InlineData("same", true)]
        [InlineData("different", false)]
        public void CompareProperties_HiddenProperty_ComparesMostDerivedDeclaration(string otherValue, bool expected)
        {
            HidingEntity x = new() { X = "same" };
            HidingEntity y = new() { X = otherValue };
            ((HidingBaseEntity)y).X = 7;

            PropertiesComparer.CompareProperties(x, y).Should().Be(expected);
        }

        [Theory]
        [InlineData("upper", true)]
        [InlineData("different", false)]
        public void CompareProperties_NamesDifferingInCase_ComparesEachExactName(string otherValue, bool expected)
        {
            CaseEntity x = new() { Code = "mixed", CODE = "upper" };
            CaseEntity y = new() { Code = "mixed", CODE = otherValue };

            PropertiesComparer.CompareProperties(x, y).Should().Be(expected);
        }

        [Fact]
        public void CompareProperties_ExplicitInterfaceImplementationWithEqualValues_ReturnsTrue() =>
            PropertiesComparer.CompareProperties<IFoo, IFoo>(new FooExp(1), new FooExp(1)).Should().BeTrue();

        [Fact]
        public void CompareProperties_ExplicitInterfaceImplementationWithDifferentValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<IFoo, IFoo>(new FooExp(1), new FooExp(2)).Should().BeFalse();

        [Fact]
        public void CompareProperties_ExplicitInterfaceImplementationWithOrderedPropertiesAndDifferentValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<IFoo, IFoo>(new FooExp(1), new FooExp(2), [nameof(IFoo.X)]).Should().BeFalse();

        [Fact]
        public void CompareProperties_ExplicitInheritedInterfaceImplementationWithDifferentValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<IDerivedFoo, IDerivedFoo>(new DerivedFooExp(1), new DerivedFooExp(2)).Should().BeFalse();

        [Fact]
        public void CompareProperties_PublicPropertyOutsideInterfaceWithDifferentPublicValue_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<IFoo, IFoo>(new FooWithExtra(1, 2), new FooWithExtra(1, 3)).Should().BeFalse();

        [Fact]
        public void CompareProperties_PublicInterfaceExplicitImplementationWithDifferentValues_ReturnsFalse() =>
            PropertiesComparer.CompareProperties<IPublicFoo, IPublicFoo>(new PublicFooExp(1), new PublicFooExp(2)).Should().BeFalse();
    }
}
