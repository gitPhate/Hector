using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests
{
    public class BaseServiceFixtureTests
    {
        private readonly FakeDatabase<ITestDatabaseProvider> _database = new();

        private sealed class ServiceFixture(ITestDatabaseProvider provider, bool enableLogging = false)
            : BaseServiceFixture(new TestContext(), true, provider, enableLogging)
        {
            public Action<IServiceCollection>? Register { get; init; }
            public string? ReceivedConnectionString { get; private set; }
            public IConfiguration? ReceivedConfiguration { get; private set; }
            public List<string> Hooks { get; } = [];

            protected override void ConfigureServices(IServiceCollection services, IConfiguration configuration, string connectionString)
            {
                ReceivedConfiguration = configuration;
                ReceivedConnectionString = connectionString;
                Register?.Invoke(services);
            }

            protected override ValueTask SeedCoreAsync(IServiceScope scope)
            {
                Hooks.Add("seed");
                return ValueTask.CompletedTask;
            }

            protected override ValueTask InitializeCoreAsync()
            {
                Hooks.Add("initialize");
                return ValueTask.CompletedTask;
            }
        }

        private sealed class ScopedService;

        private sealed class CapturingSingleton(ScopedService scoped)
        {
            public ScopedService Scoped { get; } = scoped;
        }

        private sealed class RecordingDisposable(List<string> events) : IDisposable
        {
            public void Dispose() => events.Add("service provider disposed");
        }

        private sealed class ThrowingDisposable : IDisposable
        {
            public void Dispose() => throw new NotSupportedException("dispose failed");
        }

        [Fact]
        public void ServiceProvider_BeforeInitialization_ThrowsInvalidOperationException()
        {
            ServiceFixture fixture = new(_database.Provider);

            Func<IServiceProvider> act = () => fixture.ServiceProvider;

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public async Task InitializeAsync_ConfigureServices_GetsTheLeasedConnectionStringAndTheContextConfiguration()
        {
            await using ServiceFixture fixture = new(_database.Provider);
            fixture.Context.Configuration["key"] = "value";

            await fixture.InitializeAsync();

            fixture.ReceivedConnectionString.Should().Be(FakeDatabase<ITestDatabaseProvider>.ConnectionString);
            fixture.ReceivedConfiguration!["key"].Should().Be("value");
            fixture.ServiceProvider.GetRequiredService<IConfiguration>().Should().BeSameAs(fixture.ReceivedConfiguration);
        }

        [Fact]
        public async Task InitializeAsync_SingletonCapturingAScopedService_ThrowsAggregateException()
        {
            await using ServiceFixture fixture = new(_database.Provider)
            {
                Register = services => services.AddScoped<ScopedService>().AddSingleton<CapturingSingleton>()
            };

            Func<Task> act = async () => await fixture.InitializeAsync();

            await act.Should().ThrowAsync<AggregateException>();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task InitializeAsync_EnableLogging_DecidesWhetherLoggingIsRegistered(bool enableLogging)
        {
            await using ServiceFixture fixture = new(_database.Provider, enableLogging);

            await fixture.InitializeAsync();

            (fixture.ServiceProvider.GetService<ILoggerFactory>() is not null).Should().Be(enableLogging);
        }

        [Fact]
        public async Task InitializeAsync_InitializeHook_RunsAfterSeeding()
        {
            await using ServiceFixture fixture = new(_database.Provider);

            await fixture.InitializeAsync();

            fixture.Hooks.Should().Equal("seed", "initialize");
        }

        [Fact]
        public async Task DisposeAsync_Initialized_DisposesTheServiceProviderBeforeReleasingTheLease()
        {
            ServiceFixture fixture = new(_database.Provider)
            {
                Register = services => services.AddSingleton(_ => new RecordingDisposable(_database.Events))
            };
            await fixture.InitializeAsync();
            fixture.ServiceProvider.GetRequiredService<RecordingDisposable>();

            await fixture.DisposeAsync();

            _database.Events.Should().Equal("service provider disposed", FakeDatabase<ITestDatabaseProvider>.LeaseReleased);
        }

        [Fact]
        public async Task DisposeAsync_ServiceThrowingOnDispose_StillReleasesAndDisposesTheProvider()
        {
            FakeDatabase<IFixtureOwnedDatabaseProvider> database = new();
            ServiceFixture fixture = new(database.Provider)
            {
                Register = services => services.AddSingleton<ThrowingDisposable>()
            };
            await fixture.InitializeAsync();
            fixture.ServiceProvider.GetRequiredService<ThrowingDisposable>();

            Func<Task> act = async () => await fixture.DisposeAsync();

            await act.Should().ThrowAsync<NotSupportedException>();
            database.Events.Should().Equal(FakeDatabase<IFixtureOwnedDatabaseProvider>.LeaseReleased);
            await database.Provider.Received(1).DisposeAsync();
        }

        [Fact]
        public async Task DisposeAsync_SeveralFailingSteps_ThrowsAggregateExceptionWithAllOfThem()
        {
            FakeDatabase<IFixtureOwnedDatabaseProvider> database = new();
            database.Provider.DisposeAsync().Returns(_ => throw new TimeoutException());
            ServiceFixture fixture = new(database.Provider)
            {
                Register = services => services.AddSingleton<ThrowingDisposable>()
            };
            await fixture.InitializeAsync();
            fixture.ServiceProvider.GetRequiredService<ThrowingDisposable>();

            Func<Task> act = async () => await fixture.DisposeAsync();

            (await act.Should().ThrowAsync<AggregateException>())
                .Which.InnerExceptions.Should().SatisfyRespectively(
                    first => first.Should().BeOfType<NotSupportedException>(),
                    second => second.Should().BeOfType<TimeoutException>());
        }

        [Fact]
        public async Task ExecuteSqlFileAsync_Initialized_HandsTheProviderTheResolvedDaoAndThePath()
        {
            await using ServiceFixture fixture = new(_database.Provider);
            await fixture.InitializeAsync();

            await fixture.ExecuteSqlFileAsync("seed.sql");

            await _database.Provider.Received(1).ExecuteSqlFileAsync(_database.Dao, "seed.sql", Arg.Any<CancellationToken>());
        }
    }
}
