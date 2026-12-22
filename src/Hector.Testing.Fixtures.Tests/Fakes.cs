using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests
{
    /// <summary>A substituted database provider whose lease records its release in <see cref="Events"/>.</summary>
    internal sealed class FakeDatabase<TProvider>
        where TProvider : class, ITestDatabaseProvider
    {
        public const string ConnectionString = "Host=leased";
        public const string LeaseReleased = "lease released";

        public List<string> Events { get; } = [];
        public IAsyncDao Dao { get; } = Substitute.For<IAsyncDao>();
        public TProvider Provider { get; }

        public FakeDatabase(params Type[] additionalInterfaces)
        {
            Provider = (TProvider)Substitute.For([typeof(TProvider), .. additionalInterfaces], []);

            Provider
                .AcquireAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(_ => new TestDatabaseLease(ConnectionString, () =>
                {
                    Events.Add(LeaseReleased);
                    return ValueTask.CompletedTask;
                }));

            Provider
                .When(x => x.AddAsyncDao(Arg.Any<IServiceCollection>(), Arg.Any<string>()))
                .Do(call => call.Arg<IServiceCollection>().AddSingleton(Dao));
        }
    }

    internal static class Scopes
    {
        public static IServiceScope NewScope() => new ServiceCollection().BuildServiceProvider().CreateScope();
    }

    internal class PlainTestFixture(TestContext context, ITestDatabaseProvider provider) : BaseTestFixture(context, true, provider)
    {
        public List<string> Hooks { get; } = [];
        public string? ConnectionStringSeenBySeed { get; private set; }
        public Dictionary<string, string?> Extra { get; } = [];
        public bool FailSeeding { get; init; }

        public Dictionary<string, string?> AppConfigurations => BuildAppConfigurations();

        protected override ValueTask SeedCoreAsync(IServiceScope scope)
        {
            if (FailSeeding)
            {
                throw new NotSupportedException("seed failed");
            }

            ConnectionStringSeenBySeed = Context.ConnectionString;
            Hooks.Add("seed");
            return ValueTask.CompletedTask;
        }

        protected override ValueTask SetupCoreAsync()
        {
            Hooks.Add("setup");
            return ValueTask.CompletedTask;
        }

        protected override IReadOnlyDictionary<string, string?> GetExtraAppConfigurations() => Extra;
    }
}
