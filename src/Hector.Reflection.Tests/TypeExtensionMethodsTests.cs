using System;
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
using FluentAssertions;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class TypeExtensionMethodsTests
    {
        public enum Color
        {
            Red,
            Green
        }

        public struct Point
        {
            public int X { get; set; }
            public int Y { get; set; }
        }

        public delegate void CustomDelegate();

        public interface ISample
        {
        }

        private class ReadOnlyOnlyDictionary : IReadOnlyDictionary<string, int>
        {
            public int this[string key] => throw new NotSupportedException();
            public IEnumerable<string> Keys => [];
            public IEnumerable<int> Values => [];
            public int Count => 0;
            public bool ContainsKey(string key) => false;
            public bool TryGetValue(string key, out int value)
            {
                value = 0;
                return false;
            }
            public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => throw new NotSupportedException();
            IEnumerator IEnumerable.GetEnumerator() => throw new NotSupportedException();
        }

        [Fact]
        public void GetDefaultValue_ValueType_ReturnsZero() =>
            typeof(int).GetDefaultValue().Should().Be(0);

        [Fact]
        public void GetDefaultValue_ReferenceType_ReturnsNull() =>
            typeof(string).GetDefaultValue().Should().BeNull();

        [Fact]
        public void GetDefaultValue_NullableType_ReturnsNull() =>
            typeof(int?).GetDefaultValue().Should().BeNull();

        [Fact]
        public void GetDefaultValue_Struct_ReturnsDefaultStruct() =>
            typeof(Point).GetDefaultValue().Should().Be(default(Point));

        [Theory]
        [InlineData(typeof(string))]
        [InlineData(typeof(bool))]
        [InlineData(typeof(int))]
        [InlineData(typeof(decimal))]
        [InlineData(typeof(DateTime))]
        [InlineData(typeof(Color))]
        [InlineData(typeof(int?))]
        [InlineData(typeof(decimal?))]
        [InlineData(typeof(DateTime?))]
        [InlineData(typeof(Color?))]
        public void IsSimpleType_SimpleType_ReturnsTrue(Type type) =>
            type.IsSimpleType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(Entity))]
        [InlineData(typeof(object))]
        [InlineData(typeof(Guid))]
        [InlineData(typeof(TimeSpan))]
        [InlineData(typeof(Point))]
        public void IsSimpleType_NotSimpleType_ReturnsFalse(Type type) =>
            type.IsSimpleType().Should().BeFalse();

        [Theory]
        [InlineData(typeof(int?), typeof(int))]
        [InlineData(typeof(Color?), typeof(Color))]
        [InlineData(typeof(Point?), typeof(Point))]
        public void GetNonNullableType_NullableType_ReturnsUnderlyingType(Type type, Type expected) =>
            type.GetNonNullableType().Should().Be(expected);

        [Theory]
        [InlineData(typeof(int))]
        [InlineData(typeof(string))]
        [InlineData(typeof(Entity))]
        [InlineData(typeof(List<int>))]
        public void GetNonNullableType_NonNullableType_ReturnsSameType(Type type) =>
            type.GetNonNullableType().Should().Be(type);

        [Theory]
        [InlineData(typeof(int?))]
        [InlineData(typeof(Color?))]
        [InlineData(typeof(Point?))]
        public void IsNullableType_NullableType_ReturnsTrue(Type type) =>
            type.IsNullableType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(int))]
        [InlineData(typeof(string))]
        [InlineData(typeof(Entity))]
        [InlineData(typeof(List<int>))]
        public void IsNullableType_NonNullableType_ReturnsFalse(Type type) =>
            type.IsNullableType().Should().BeFalse();

        [Fact]
        public void IsNullableType_Null_ReturnsFalse() =>
            ((Type?)null).IsNullableType().Should().BeFalse();

        [Theory]
        [InlineData(typeof(byte))]
        [InlineData(typeof(sbyte))]
        [InlineData(typeof(short))]
        [InlineData(typeof(ushort))]
        [InlineData(typeof(int))]
        [InlineData(typeof(uint))]
        [InlineData(typeof(long))]
        [InlineData(typeof(ulong))]
        [InlineData(typeof(float))]
        [InlineData(typeof(double))]
        [InlineData(typeof(decimal))]
        [InlineData(typeof(char))]
        [InlineData(typeof(Color))]
        [InlineData(typeof(byte?))]
        [InlineData(typeof(int?))]
        [InlineData(typeof(long?))]
        [InlineData(typeof(double?))]
        [InlineData(typeof(decimal?))]
        [InlineData(typeof(char?))]
        [InlineData(typeof(Color?))]
        public void IsNumericType_NumericType_ReturnsTrue(Type type) =>
            type.IsNumericType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(bool))]
        [InlineData(typeof(bool?))]
        [InlineData(typeof(string))]
        [InlineData(typeof(DateTime))]
        [InlineData(typeof(DateTime?))]
        [InlineData(typeof(Entity))]
        [InlineData(typeof(Point))]
        public void IsNumericType_NonNumericType_ReturnsFalse(Type type) =>
            type.IsNumericType().Should().BeFalse();

        [Fact]
        public void IsNumericType_Null_ReturnsFalse() =>
            ((Type?)null).IsNumericType().Should().BeFalse();

        [Theory]
        [InlineData(typeof(Tuple<int>))]
        [InlineData(typeof(Tuple<int, string>))]
        [InlineData(typeof(Tuple<int, int, int, int, int, int, int>))]
        [InlineData(typeof(Tuple<int, int, int, int, int, int, int, Tuple<int>>))]
        [InlineData(typeof(Tuple<int, int, int, int, int, int, int, Tuple<int, int, int, int, int, int, int, Tuple<int>>>))]
        public void IsTupleType_Tuple_ReturnsTrue(Type type) =>
            type.IsTupleType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(ValueTuple<int>))]
        [InlineData(typeof(ValueTuple<int, int>))]
        [InlineData(typeof(Tuple<int, int, int, int, int, int, int, int>))]
        [InlineData(typeof(List<int>))]
        [InlineData(typeof(int))]
        public void IsTupleType_NotATuple_ReturnsFalse(Type type) =>
            type.IsTupleType().Should().BeFalse();

        [Theory]
        [InlineData(typeof(ValueTuple<int>))]
        [InlineData(typeof(ValueTuple<int, string>))]
        [InlineData(typeof(ValueTuple<int, int, int, int, int, int, int>))]
        [InlineData(typeof(ValueTuple<int, int, int, int, int, int, int, ValueTuple<int>>))]
        [InlineData(typeof(ValueTuple<int, int, int, int, int, int, int, ValueTuple<int, int, int, int, int, int, int, ValueTuple<int>>>))]
        public void IsValueTupleType_ValueTuple_ReturnsTrue(Type type) =>
            type.IsValueTupleType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(Tuple<int>))]
        [InlineData(typeof(Tuple<int, int>))]
        [InlineData(typeof(ValueTuple<int, int, int, int, int, int, int, int>))]
        [InlineData(typeof(List<int>))]
        [InlineData(typeof(int))]
        public void IsValueTupleType_NotAValueTuple_ReturnsFalse(Type type) =>
            type.IsValueTupleType().Should().BeFalse();

        [Theory]
        [InlineData(typeof(Dictionary<string, int>))]
        [InlineData(typeof(Hashtable))]
        [InlineData(typeof(IDictionary))]
        [InlineData(typeof(IDictionary<string, object>))]
        [InlineData(typeof(IReadOnlyDictionary<string, object>))]
        [InlineData(typeof(ReadOnlyOnlyDictionary))]
        [InlineData(typeof(ExpandoObject))]
        public void IsDictionaryType_Dictionary_ReturnsTrue(Type type) =>
            type.IsDictionaryType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(List<int>))]
        [InlineData(typeof(string))]
        [InlineData(typeof(Entity))]
        [InlineData(typeof(IEnumerable<KeyValuePair<string, int>>))]
        public void IsDictionaryType_NotADictionary_ReturnsFalse(Type type) =>
            type.IsDictionaryType().Should().BeFalse();

        [Fact]
        public void IsDerivedType_DerivedType_ReturnsTrue() =>
            typeof(ConcreteEntity).IsDerivedType<BaseEntity>().Should().BeTrue();

        [Fact]
        public void IsDerivedType_SameType_ReturnsTrue() =>
            typeof(Entity).IsDerivedType<Entity>().Should().BeTrue();

        [Fact]
        public void IsDerivedType_ImplementedInterface_ReturnsTrue() =>
            typeof(List<int>).IsDerivedType<IEnumerable<int>>().Should().BeTrue();

        [Fact]
        public void IsDerivedType_UnrelatedType_ReturnsFalse() =>
            typeof(Entity).IsDerivedType<BaseEntity>().Should().BeFalse();

        [Fact]
        public void IsDerivedType_BaseTypeAsDerived_ReturnsFalse() =>
            typeof(BaseEntity).IsDerivedType<ConcreteEntity>().Should().BeFalse();

        [Theory]
        [InlineData(typeof(ConcreteEntity))]
        [InlineData(typeof(Point))]
        [InlineData(typeof(string))]
        public void IsConcreteType_ConcreteType_ReturnsTrue(Type type) =>
            type.IsConcreteType().Should().BeTrue();

        [Theory]
        [InlineData(typeof(BaseEntity))]
        [InlineData(typeof(ISample))]
        [InlineData(typeof(int[]))]
        [InlineData(typeof(object))]
        [InlineData(typeof(Action))]
        [InlineData(typeof(CustomDelegate))]
        public void IsConcreteType_NonConcreteType_ReturnsFalse(Type type) =>
            type.IsConcreteType().Should().BeFalse();

    }
}
