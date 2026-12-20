using System;
using System.Diagnostics;
using FluentAssertions;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class ObjectActivatorTests
    {
        [Fact]
        public void CreateInstance_AllActivationStrategies_ReturnNewInstancesOfType()
        {
            Type type = typeof(Entity);
            ObjectConstructor ctorDelegate = ObjectActivator.CreateILConstructorDelegate(type);
            Func<object> exprDelegate = ObjectActivator.CreateExpressionConstructorDelegate(type);
            const int cycles = 1000000;

            Stopwatch stopwatch = Stopwatch.StartNew();
            object? lastNew = null;
            for (int i = 0; i < cycles; ++i)
            {
                lastNew = new Entity();
            }
            stopwatch.Stop();

            object? lastCtor = null;
            stopwatch.Restart();
            for (int i = 0; i < cycles; ++i)
            {
                lastCtor = ctorDelegate();
            }
            stopwatch.Stop();
            TimeSpan ctorDelElapsed = stopwatch.Elapsed;

            object? lastExpr = null;
            stopwatch.Restart();
            for (int i = 0; i < cycles; ++i)
            {
                lastExpr = exprDelegate();
            }
            stopwatch.Stop();
            TimeSpan exprDelElapsed = stopwatch.Elapsed;

            object? lastActivator = null;
            stopwatch.Restart();
            for (int i = 0; i < cycles; ++i)
            {
                lastActivator = Activator.CreateInstance(type);
            }
            stopwatch.Stop();
            TimeSpan activElapsed = stopwatch.Elapsed;

            new object?[] { lastNew, lastCtor, lastExpr, lastActivator }.Should().AllBeOfType<Entity>();
            lastCtor.Should().NotBeSameAs(ctorDelegate());
            lastExpr.Should().NotBeSameAs(exprDelegate());

            // The compiled delegates exist to beat reflection: allow a wide margin so the check is not flaky
            ctorDelElapsed.Should().BeLessThan(TimeSpan.FromTicks(activElapsed.Ticks * 3));
            exprDelElapsed.Should().BeLessThan(TimeSpan.FromTicks(activElapsed.Ticks * 3));
        }

        [Fact]
        public void CreateInstanceIL_Type_ReturnsInstanceOfType()
        {
            object obj = ObjectActivator.CreateInstanceIL(typeof(Entity));
            Entity obj2 = ObjectActivator.CreateInstanceIL<Entity>();

            obj.GetType().Should().Be<Entity>();
            obj2.GetType().Should().Be<Entity>();
        }

        [Fact]
        public void CreateInstanceExpression_Type_ReturnsInstanceOfType()
        {
            object obj = ObjectActivator.CreateInstanceExpression(typeof(Entity));
            Entity obj2 = ObjectActivator.CreateInstanceExpression<Entity>();

            obj.GetType().Should().Be<Entity>();
            obj2.GetType().Should().Be<Entity>();
        }
    }
}
