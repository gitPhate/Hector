using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Threading.Tests
{
    public class AsyncLazyTests
    {
        [Fact]
        public void Constructor_FactoryNotAccessed_DoesNotInvokeFactory()
        {
            int calls = 0;

            _ = new AsyncLazy<int>(() => { calls++; return Task.FromResult(1); });

            calls.Should().Be(0);
        }

        [Fact]
        public async Task Value_AccessedRepeatedly_InvokesFactoryOnceAndReturnsSameResult()
        {
            int calls = 0;
            AsyncLazy<int> lazy = new(() => Task.FromResult(++calls));

            int first = await lazy.Value;
            int second = await lazy.Value;

            first.Should().Be(1);
            second.Should().Be(1);
            calls.Should().Be(1);
        }

        [Fact]
        public async Task Value_ConcurrentAccess_InvokesFactoryOnce()
        {
            int calls = 0;
            AsyncLazy<int> lazy = new(async () =>
            {
                Interlocked.Increment(ref calls);
                await Task.Delay(50);
                return 42;
            });

            int[] results = await Task.WhenAll(
                Task.Run(() => lazy.Value),
                Task.Run(() => lazy.Value),
                Task.Run(() => lazy.Value));

            results.Should().Equal(42, 42, 42);
            calls.Should().Be(1);
        }

        [Fact]
        public async Task Value_FactoryTaskFails_ThrowsOnEveryAwaitWithoutRerunningFactory()
        {
            int calls = 0;
            AsyncLazy<int> lazy = new(() => { calls++; return Task.FromException<int>(new InvalidOperationException("boom")); });

            Func<Task> first = async () => await lazy.Value;
            Func<Task> second = async () => await lazy.Value;

            await first.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
            await second.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
            calls.Should().Be(1);
        }

        [Fact]
        public void Value_FactoryThrowsSynchronouslyWithDefaultMode_DoesNotRerunFactory()
        {
            int calls = 0;
            AsyncLazy<int> lazy = new(() => { calls++; throw new InvalidOperationException("boom"); });

            Action access = () => _ = lazy.Value;

            access.Should().Throw<InvalidOperationException>().WithMessage("boom");
            access.Should().Throw<InvalidOperationException>().WithMessage("boom");
            calls.Should().Be(1);
        }

        [Fact]
        public async Task Value_FactoryThrowsSynchronouslyWithPublicationOnly_RerunsFactory()
        {
            int calls = 0;
            AsyncLazy<int> lazy = new(
                () => ++calls == 1 ? throw new InvalidOperationException("boom") : Task.FromResult(calls),
                LazyThreadSafetyMode.PublicationOnly);

            Action firstAccess = () => _ = lazy.Value;

            firstAccess.Should().Throw<InvalidOperationException>().WithMessage("boom");
            (await lazy.Value).Should().Be(2);
            (await lazy.Value).Should().Be(2);
        }

        [Fact]
        public async Task NonGenericValue_FactoryThrowsSynchronouslyWithPublicationOnly_RerunsFactory()
        {
            int calls = 0;
            AsyncLazy lazy = new(
                () => ++calls == 1 ? throw new InvalidOperationException("boom") : Task.CompletedTask,
                LazyThreadSafetyMode.PublicationOnly);

            Action firstAccess = () => _ = lazy.Value;

            firstAccess.Should().Throw<InvalidOperationException>().WithMessage("boom");
            await lazy.Value;
            await lazy.Value;
            calls.Should().Be(2);
        }

        [Fact]
        public async Task NonGenericValue_AccessedRepeatedly_InvokesFactoryOnce()
        {
            int calls = 0;
            AsyncLazy lazy = new(() => { calls++; return Task.CompletedTask; });

            await lazy.Value;
            await lazy.Value;

            calls.Should().Be(1);
        }
    }
}
