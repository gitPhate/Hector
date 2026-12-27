using System;
using System.Reflection.Emit;
using FluentAssertions;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class ObjectActivatorTests
    {
        public readonly struct Pair
        {
            public Pair(int number, string text)
            {
                Number = number;
                Text = text;
            }

            public int Number { get; }
            public string Text { get; }
        }

        public readonly struct Initialized
        {
            public Initialized()
            {
                Source = "constructed";
            }

            public string Source { get; }
        }

        public class MultipleConstructors
        {
            public MultipleConstructors()
            {
                Source = "empty";
            }

            public MultipleConstructors(int value)
            {
                Source = $"int:{value}";
            }

            public MultipleConstructors(string value)
            {
                Source = $"string:{value}";
            }

            public string Source { get; }
        }

        private static readonly DateTime SampleDate = new(2024, 5, 17);

        private static readonly Entity4 ExpectedEntity4 = new(50, "Drug Z", "Problem Z", SampleDate);

        private static readonly object?[] Entity4Args = [50, "Drug Z", "Problem Z", SampleDate];

        [Fact]
        public void CreateILConstructorDelegate_TypeWithoutParameterlessConstructor_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateILConstructorDelegate(typeof(Entity4));

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(Entity4).FullName}*");
        }

        [Fact]
        public void CreateExpressionConstructorDelegate_TypeWithoutParameterlessConstructor_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateExpressionConstructorDelegate(typeof(Entity4));

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(Entity4).FullName}*");
        }

        [Fact]
        public void CreateILConstructorDelegate_EachCall_ReturnsNewInstance()
        {
            ObjectConstructor constructor = ObjectActivator.CreateILConstructorDelegate(typeof(Entity));

            object first = constructor();
            object second = constructor();

            first.Should().BeOfType<Entity>();
            second.Should().BeOfType<Entity>().And.NotBeSameAs(first);
        }

        [Fact]
        public void CreateExpressionConstructorDelegate_EachCall_ReturnsNewInstance()
        {
            Func<object> constructor = ObjectActivator.CreateExpressionConstructorDelegate(typeof(Entity));

            object first = constructor();
            object second = constructor();

            first.Should().BeOfType<Entity>();
            second.Should().BeOfType<Entity>().And.NotBeSameAs(first);
        }

        [Fact]
        public void CreateInstanceIL_Type_ReturnsInstanceOfType() =>
            ObjectActivator.CreateInstanceIL(typeof(Entity)).Should().BeOfType<Entity>();

        [Fact]
        public void CreateInstanceIL_Generic_ReturnsInstanceOfType() =>
            ObjectActivator.CreateInstanceIL<Entity>().Should().BeOfType<Entity>();

        [Fact]
        public void CreateInstanceExpression_Type_ReturnsInstanceOfType() =>
            ObjectActivator.CreateInstanceExpression(typeof(Entity)).Should().BeOfType<Entity>();

        [Fact]
        public void CreateInstanceExpression_Generic_ReturnsInstanceOfType() =>
            ObjectActivator.CreateInstanceExpression<Entity>().Should().BeOfType<Entity>();

        [Fact]
        public void CreateILConstructorDelegate_Struct_ReturnsBoxedStruct() =>
            ObjectActivator.CreateILConstructorDelegate(typeof(Initialized))()
                .Should().BeOfType<Initialized>().Which.Source.Should().Be("constructed");

        [Fact]
        public void CreateExpressionConstructorDelegate_Struct_ReturnsBoxedStruct() =>
            ObjectActivator.CreateExpressionConstructorDelegate(typeof(Initialized))()
                .Should().BeOfType<Initialized>().Which.Source.Should().Be("constructed");

        [Fact]
        public void CreateInstanceIL_GenericStruct_RunsConstructor() =>
            ObjectActivator.CreateInstanceIL<Initialized>().Source.Should().Be("constructed");

        [Fact]
        public void CreateInstanceExpression_GenericStruct_RunsConstructor() =>
            ObjectActivator.CreateInstanceExpression<Initialized>().Source.Should().Be("constructed");

        [Fact]
        public void CreateILConstructorDelegate_StructWithoutParameterlessConstructor_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateILConstructorDelegate(typeof(Pair));

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(Pair).FullName}*");
        }

        [Fact]
        public void CreateExpressionConstructorDelegate_StructWithoutParameterlessConstructor_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateExpressionConstructorDelegate(typeof(Pair));

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(Pair).FullName}*");
        }

        [Fact]
        public void CreateConstructorDelegate_SingleConstructor_PassesReferenceAndValueTypeArguments()
        {
            Func<object[], object> constructor = ObjectActivator.CreateConstructorDelegate(typeof(Entity4));

            object result = constructor(Entity4Args!);

            result.Should().BeOfType<Entity4>().Which.Should().BeEquivalentTo(ExpectedEntity4);
        }

        [Fact]
        public void CreateConstructorDelegate_EachCall_ReturnsNewInstance()
        {
            Func<object[], object> constructor = ObjectActivator.CreateConstructorDelegate(typeof(Entity4));

            object first = constructor(Entity4Args!);
            object second = constructor(Entity4Args!);

            second.Should().NotBeSameAs(first);
        }

        [Fact]
        public void CreateConstructorDelegate_NullForNullableParameter_PassesNull()
        {
            Func<object[], object> constructor = ObjectActivator.CreateConstructorDelegate(typeof(Entity4));

            object result = constructor([1, "a", "b", null!]);

            result.Should().BeOfType<Entity4>().Which.Date.Should().BeNull();
        }

        [Fact]
        public void CreateConstructorDelegate_Struct_ReturnsBoxedStruct()
        {
            Func<object[], object> constructor = ObjectActivator.CreateConstructorDelegate(typeof(Pair));

            object result = constructor([7, "seven"]);

            result.Should().BeOfType<Pair>().Which.Should().BeEquivalentTo(new Pair(7, "seven"));
        }

        [Fact]
        public void CreateConstructorDelegate_SeveralConstructors_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateConstructorDelegate(typeof(MultipleConstructors));

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(MultipleConstructors).FullName}*");
        }

        [Fact]
        public void CreateConstructorDelegate_WithSignature_PicksMatchingConstructor()
        {
            Func<object[], object> constructor = ObjectActivator.CreateConstructorDelegate(typeof(MultipleConstructors), [typeof(string)]);

            object result = constructor(["x"]);

            result.Should().BeOfType<MultipleConstructors>().Which.Source.Should().Be("string:x");
        }

        [Fact]
        public void CreateConstructorDelegate_WithEmptySignature_PicksParameterlessConstructor()
        {
            Func<object[], object> constructor = ObjectActivator.CreateConstructorDelegate(typeof(MultipleConstructors), Type.EmptyTypes);

            object result = constructor([]);

            result.Should().BeOfType<MultipleConstructors>().Which.Source.Should().Be("empty");
        }

        [Fact]
        public void CreateConstructorDelegate_SignatureWithoutMatch_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateConstructorDelegate(typeof(MultipleConstructors), [typeof(DateTime)]);

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(MultipleConstructors).FullName}*");
        }

        [Fact]
        public void CreateDynamicConstructor_SingleConstructor_BuildsInstance()
        {
            DynamicMethod constructor = ObjectActivator.CreateDynamicConstructor(typeof(Entity4));

            object? result = constructor.Invoke(null, Entity4Args);

            result.Should().BeOfType<Entity4>().Which.Should().BeEquivalentTo(ExpectedEntity4);
        }

        [Fact]
        public void CreateDynamicConstructor_NullForNullableParameter_PassesNull()
        {
            DynamicMethod constructor = ObjectActivator.CreateDynamicConstructor(typeof(Entity4));

            object? result = constructor.Invoke(null, [1, "a", "b", null]);

            result.Should().BeOfType<Entity4>().Which.Date.Should().BeNull();
        }

        [Fact]
        public void CreateDynamicConstructor_SeveralConstructors_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateDynamicConstructor(typeof(MultipleConstructors));

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(MultipleConstructors).FullName}*");
        }

        [Fact]
        public void CreateDynamicConstructor_WithSignature_PicksMatchingConstructor()
        {
            DynamicMethod constructor = ObjectActivator.CreateDynamicConstructor(typeof(MultipleConstructors), [typeof(int)]);

            object? result = constructor.Invoke(null, [3]);

            result.Should().BeOfType<MultipleConstructors>().Which.Source.Should().Be("int:3");
        }

        [Fact]
        public void CreateDynamicConstructor_SignatureWithoutMatch_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateDynamicConstructor(typeof(MultipleConstructors), [typeof(DateTime)]);

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(MultipleConstructors).FullName}*");
        }

        [Fact]
        public void CreateInstance_SingleConstructor_BuildsInstanceWithArguments()
        {
            object? result = ObjectActivator.CreateInstance(typeof(Entity4), Entity4Args!);

            result.Should().BeOfType<Entity4>().Which.Should().BeEquivalentTo(ExpectedEntity4);
        }

        [Fact]
        public void CreateInstance_NullForNullableParameter_PassesNull()
        {
            object? result = ObjectActivator.CreateInstance(typeof(Entity4), [1, "a", "b", null!]);

            result.Should().BeOfType<Entity4>().Which.Date.Should().BeNull();
        }

        [Fact]
        public void CreateInstance_SeveralConstructors_ThrowsNotSupportedException()
        {
            Action act = () => ObjectActivator.CreateInstance(typeof(MultipleConstructors), []);

            act.Should().Throw<NotSupportedException>().WithMessage($"*{typeof(MultipleConstructors).FullName}*");
        }

        [Fact]
        public void CreateInstance_WithSignature_PicksMatchingConstructor()
        {
            object? result = ObjectActivator.CreateInstance(typeof(MultipleConstructors), [typeof(string)], ["y"]);

            result.Should().BeOfType<MultipleConstructors>().Which.Source.Should().Be("string:y");
        }
    }
}
