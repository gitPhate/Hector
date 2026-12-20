using System;
using System.Collections.Generic;
using FluentAssertions;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class TypeExtensionMethodsTests
    {
        [Fact]
        public void IsSimpleType_PrimitiveAndClass_ReturnsExpected()
        {
            typeof(int).IsSimpleType().Should().BeTrue();
            typeof(Entity).IsSimpleType().Should().BeFalse();
        }

        [Fact]
        public void GetNonNullableType_NullableAndPlain_ReturnsUnderlyingType()
        {
            typeof(int?).GetNonNullableType().Should().Be(typeof(int));
            typeof(int).GetNonNullableType().Should().Be(typeof(int));
            typeof(Entity).GetNonNullableType().Should().Be(typeof(Entity));
        }

        [Fact]
        public void IsNullableType_NullableAndPlain_ReturnsExpected()
        {
            typeof(int?).IsNullableType().Should().BeTrue();
            typeof(int).IsNullableType().Should().BeFalse();
            typeof(Entity).IsNullableType().Should().BeFalse();
        }

        [Fact]
        public void IsNumericType_NumericAndNonNumeric_ReturnsExpected()
        {
            typeof(int).IsNumericType().Should().BeTrue();
            typeof(string).IsNumericType().Should().BeFalse();
            typeof(Entity).IsNumericType().Should().BeFalse();
        }

        [Fact]
        public void IsTupleType_ReferenceTuple_ReturnsTrueOnlyForTuple()
        {
            typeof(Tuple<int, int>).IsTupleType().Should().BeTrue();
            typeof(ValueTuple<int, int>).IsTupleType().Should().BeFalse();
            typeof(int).IsTupleType().Should().BeFalse();
        }

        [Fact]
        public void IsValueTupleType_ValueTuple_ReturnsTrueOnlyForValueTuple()
        {
            typeof(ValueTuple<int, int>).IsValueTupleType().Should().BeTrue();
            typeof(Tuple<int, int>).IsValueTupleType().Should().BeFalse();
            typeof(int).IsValueTupleType().Should().BeFalse();
        }

        [Fact]
        public void IsDictionaryType_DictionaryAndList_ReturnsExpected()
        {
            typeof(Dictionary<int, int>).IsDictionaryType().Should().BeTrue();
            typeof(List<int>).IsDictionaryType().Should().BeFalse();
        }

        [Fact]
        public void IsDerivedType_DerivedAndBase_ReturnsExpected()
        {
            typeof(ConcreteEntity).IsDerivedType<BaseEntity>().Should().BeTrue();
            typeof(Entity).IsDerivedType<BaseEntity>().Should().BeFalse();
        }

        [Fact]
        public void IsConcreteType_ConcreteAndAbstractTypes_ReturnsExpected()
        {
            typeof(ConcreteEntity).IsConcreteType().Should().BeTrue();
            typeof(BaseEntity).IsConcreteType().Should().BeFalse();
            typeof(int[]).IsConcreteType().Should().BeFalse();
            typeof(object).IsConcreteType().Should().BeFalse();
        }
    }
}
