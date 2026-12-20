using System;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class AssertExtensionMethodsTests
    {
        [Fact]
        public void GetNonNullOrThrow_Class_NonNull_ReturnsSameInstance()
        {
            object value = new();

            value.GetNonNullOrThrow().Should().BeSameAs(value);
        }

        [Fact]
        public void GetNonNullOrThrow_Class_Null_ThrowsWithExplicitParamName()
        {
            string? value = null;

            Action act = () => value.GetNonNullOrThrow("custom");

                act.Should().Throw<ArgumentNullException>()
                .WithParameterName("custom");
        }

        [Fact]
        public void GetNonNullOrThrow_Class_Null_UsesCallerArgumentExpressionAsParamName()
        {
            string? myValue = null;

            Action act = () => myValue.GetNonNullOrThrow();

            act.Should().Throw<ArgumentNullException>().WithParameterName(nameof(myValue));
        }

        [Fact]
        public void GetNonNullOrThrow_Struct_NonNull_ReturnsValue()
        {
            int? value = 42;

            value.GetNonNullOrThrow().Should().Be(42);
        }

        [Fact]
        public void GetNonNullOrThrow_Struct_Null_ThrowsWithCallerArgumentExpressionAsParamName()
        {
            int? myValue = null;

            Action act = () => myValue.GetNonNullOrThrow();

            act.Should().Throw<ArgumentNullException>().WithParameterName(nameof(myValue));
        }

        [Fact]
        public void GetNonNullOrThrow_Struct_Null_ThrowsWithExplicitParamName()
        {
            int? value = null;

            Action act = () => value.GetNonNullOrThrow("custom");

                act.Should().Throw<ArgumentNullException>()
                .WithParameterName("custom");
        }

        [Fact]
        public void GetNonNullOrThrow_ClassWithExFactory_NonNull_ReturnsValueAndSkipsFactory()
        {
            string? value = "abc";
            bool invoked = false;

            string result = value.GetNonNullOrThrow(() =>
            {
                invoked = true;
                return new NotSupportedException();
            });

            result.Should().Be("abc");
            invoked.Should().BeFalse();
        }

        [Fact]
        public void GetNonNullOrThrow_ClassWithExFactory_Null_ThrowsFactoryException()
        {
            string? value = null;

            Action act = () => value.GetNonNullOrThrow(() => new NotSupportedException("custom msg"));

                act.Should().Throw<NotSupportedException>()
                .WithMessage("custom msg");
        }

        [Fact]
        public void GetNonNullOrThrow_StructWithExFactory_NonNull_ReturnsValueAndSkipsFactory()
        {
            int? value = 7;
            bool invoked = false;

            int result = value.GetNonNullOrThrow(() =>
            {
                invoked = true;
                return new NotSupportedException();
            });

            result.Should().Be(7);
            invoked.Should().BeFalse();
        }

        [Fact]
        public void GetNonNullOrThrow_StructWithExFactory_Null_ThrowsFactoryException()
        {
            int? value = null;

            Action act = () => value.GetNonNullOrThrow(() => new NotSupportedException("custom msg"));

                act.Should().Throw<NotSupportedException>()
                .WithMessage("custom msg");
        }

        private readonly record struct Point(int X, int Y);

        private static T Generic<T>(T? value) => value.GetNonNullOrThrow();

        [Fact]
        public void GetNonNullOrThrow_UnconstrainedGeneric_Null_Throws()
        {
            Action act = () => Generic<string>(null);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void GetNonNullOrThrow_UnconstrainedGeneric_NonNull_ReturnsValue() =>
            Generic("abc").Should().Be("abc");

        [Fact]
        public void GetNonNullOrThrow_NonNullableValueType_ReturnsValue()
        {
            int value = 5;

            value.GetNonNullOrThrow().Should().Be(5);
        }

        [Fact]
        public void GetNonNullOrThrow_CustomStruct_NonNull_ReturnsValue()
        {
            Point? p = new Point(1, 2);

            Point result = p.GetNonNullOrThrow();

            result.Should().Be(new Point(1, 2));
        }

        [Fact]
        public void GetNonNullOrThrow_CustomStruct_Null_Throws()
        {
            Point? p = null;

            Action act = () => p.GetNonNullOrThrow();

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void GetNonNullOrThrow_NullableInt_ResolvesToStructOverload()
        {
            int? value = 3;

            // compiles only if the struct overload (returns int, not int?) is chosen
            int result = value.GetNonNullOrThrow();

            result.Should().Be(3);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void GetValidatedOrThrow_PredicateHoldsOrNot_ReturnsValueOrThrowsArgumentException(int testValue)
        {
            Func<int, bool> func = x => x == 1;
            if (func(testValue))
            {
                int newValue = testValue.GetValidatedOrThrow(func, nameof(newValue));
                newValue.Should().Be(testValue);
            }
            else
            {
                testValue
                    .Invoking(x => x.GetValidatedOrThrow(func, nameof(x)))
                    .Should().Throw<ArgumentException>();
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("abc")]
        public void GetTextOrThrow_NullOrText_ReturnsTextOrThrowsForNull(string? testValue)
        {
            Func<string?, string> func = x => x.GetTextOrThrow(nameof(x));

            if (testValue is null)
            {
                func.Invoking(f => f(testValue)).Should().Throw<ArgumentException>();
            }
            else
            {
                string newValue = func(testValue);
                newValue.Should().Be(testValue);
            }
        }
    }
}
