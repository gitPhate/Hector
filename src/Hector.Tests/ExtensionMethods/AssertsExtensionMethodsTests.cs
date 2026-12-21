using System;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class AssertsExtensionMethodsTests
    {
        private readonly record struct Point(int X, int Y);

        private static T Generic<T>(T? value) => value.GetNonNullOrThrow();

        [Fact]
        public void GetNonNullOrThrow_NonNullClass_ReturnsSameInstance()
        {
            object value = new();

            value.GetNonNullOrThrow().Should().BeSameAs(value);
        }

        [Fact]
        public void GetNonNullOrThrow_NullClassWithParamName_ThrowsWithThatParamName()
        {
            string? value = null;

            Action act = () => value.GetNonNullOrThrow("custom");

            act.Should().Throw<ArgumentNullException>().WithParameterName("custom");
        }

        [Fact]
        public void GetNonNullOrThrow_NullClassWithoutParamName_ThrowsWithArgumentExpressionAsParamName()
        {
            string? myValue = null;

            Action act = () => myValue.GetNonNullOrThrow();

            act.Should().Throw<ArgumentNullException>().WithParameterName(nameof(myValue));
        }

        [Fact]
        public void GetNonNullOrThrow_NonNullNullableInt_ReturnsValue()
        {
            int? value = 42;

            value.GetNonNullOrThrow().Should().Be(42);
        }

        [Fact]
        public void GetNonNullOrThrow_NullNullableIntWithoutParamName_ThrowsWithArgumentExpressionAsParamName()
        {
            int? myValue = null;

            Action act = () => myValue.GetNonNullOrThrow();

            act.Should().Throw<ArgumentNullException>().WithParameterName(nameof(myValue));
        }

        [Fact]
        public void GetNonNullOrThrow_NullNullableIntWithParamName_ThrowsWithThatParamName()
        {
            int? value = null;

            Action act = () => value.GetNonNullOrThrow("custom");

            act.Should().Throw<ArgumentNullException>().WithParameterName("custom");
        }

        [Fact]
        public void GetNonNullOrThrow_NonNullClassWithExceptionFactory_ReturnsValueAndSkipsFactory()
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
        public void GetNonNullOrThrow_NullClassWithExceptionFactory_ThrowsFactoryException()
        {
            string? value = null;

            Action act = () => value.GetNonNullOrThrow(() => new NotSupportedException("custom msg"));

            act.Should().Throw<NotSupportedException>().WithMessage("custom msg");
        }

        [Fact]
        public void GetNonNullOrThrow_NonNullNullableIntWithExceptionFactory_ReturnsValueAndSkipsFactory()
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
        public void GetNonNullOrThrow_NullNullableIntWithExceptionFactory_ThrowsFactoryException()
        {
            int? value = null;

            Action act = () => value.GetNonNullOrThrow(() => new NotSupportedException("custom msg"));

            act.Should().Throw<NotSupportedException>().WithMessage("custom msg");
        }

        [Fact]
        public void GetNonNullOrThrow_NullUnconstrainedGeneric_Throws()
        {
            Action act = () => Generic<string>(null);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void GetNonNullOrThrow_NonNullUnconstrainedGeneric_ReturnsValue() =>
            Generic("abc").Should().Be("abc");

        [Fact]
        public void GetNonNullOrThrow_NonNullableValueType_ReturnsValue()
        {
            int value = 5;

            value.GetNonNullOrThrow().Should().Be(5);
        }

        [Fact]
        public void GetNonNullOrThrow_NonNullCustomStruct_ReturnsValue()
        {
            Point? p = new Point(1, 2);

            Point result = p.GetNonNullOrThrow();

            result.Should().Be(new Point(1, 2));
        }

        [Fact]
        public void GetNonNullOrThrow_NullCustomStruct_Throws()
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

        [Fact]
        public void GetValidatedOrThrow_ValidatorAccepts_ReturnsValue()
        {
            int result = 1.GetValidatedOrThrow(x => x == 1);

            result.Should().Be(1);
        }

        [Fact]
        public void GetValidatedOrThrow_ValidatorRejects_ThrowsArgumentExceptionNamedAfterCaller()
        {
            Action act = () => 2.GetValidatedOrThrow(x => x == 1);

            act.Should().Throw<ArgumentException>()
                .WithMessage(nameof(GetValidatedOrThrow_ValidatorRejects_ThrowsArgumentExceptionNamedAfterCaller) + "*");
        }

        [Fact]
        public void GetTextOrThrow_NonEmptyText_ReturnsText()
        {
            "abc".GetTextOrThrow().Should().Be("abc");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void GetTextOrThrow_NullOrEmpty_ThrowsArgumentExceptionNamedAfterCaller(string? value)
        {
            Action act = () => value.GetTextOrThrow();

            act.Should().Throw<ArgumentException>()
                .WithMessage(nameof(GetTextOrThrow_NullOrEmpty_ThrowsArgumentExceptionNamedAfterCaller) + " is null or empty");
        }
    }
}
