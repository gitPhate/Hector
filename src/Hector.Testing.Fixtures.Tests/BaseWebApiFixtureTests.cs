using FluentAssertions;
using Hector.Data;
using Hector.Testing.Fixtures.Tests.WebApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests
{
    public class BaseWebApiFixtureTests
    {
        private readonly FakeDatabase<ITestDatabaseProvider> _database = new();

        private sealed class WebApiFixture(ITestDatabaseProvider provider) : BaseWebApiFixture<Program>(new TestContext(), true, provider)
        {
            public Action<IServiceCollection>? Register { get; init; }
            public string? ConnectionStringSeenBySeed { get; private set; }
            public IServiceProvider? SeedServices { get; private set; }

            protected override void ConfigureTestServices(IServiceCollection services) => Register?.Invoke(services);

            protected override ValueTask SeedCoreAsync(IServiceScope scope)
            {
                ConnectionStringSeenBySeed = Context.ConnectionString;
                SeedServices = scope.ServiceProvider;
                return ValueTask.CompletedTask;
            }
        }

        private sealed class RecordingShutdownListener(List<string> events) : IShutdownListener
        {
            public void Stopped() => events.Add("host stopped");
        }

        private sealed class ScopedService;

        private sealed class CapturingSingleton(ScopedService scoped)
        {
            public ScopedService Scoped { get; } = scoped;
        }

        [Fact]
        public async Task InitializeAsync_Application_UsesTheDaoOfTheProvider()
        {
            _database.Dao.ConnectionString.Returns("Host=test-dao");
            await using WebApiFixture fixture = new(_database.Provider);
            await fixture.InitializeAsync();

            string response = await fixture.CreateClient().GetStringAsync("/connection-string");

            response.Should().Be("Host=test-dao");
            fixture.ServiceProvider.GetRequiredService<IAsyncDao>().Should().BeSameAs(_database.Dao);
        }

        [Fact]
        public async Task ConfigureTestServices_ApplicationRegistration_IsOverridden()
        {
            IGreeter greeter = Substitute.For<IGreeter>();
            await using WebApiFixture fixture = new(_database.Provider)
            {
                Register = services => services.AddSingleton(greeter)
            };

            await fixture.InitializeAsync();

            fixture.ServiceProvider.GetRequiredService<IGreeter>().Should().BeSameAs(greeter);
        }

        [Fact]
        public async Task InitializeAsync_ContextConfiguration_IsVisibleToTheApplication()
        {
            await using WebApiFixture fixture = new(_database.Provider);
            fixture.Context.Configuration["Greeting"] = "from the context";

            await fixture.InitializeAsync();

            fixture.ServiceProvider.GetRequiredService<IConfiguration>()["Greeting"].Should().Be("from the context");
        }

        [Fact]
        public async Task InitializeAsync_Seeding_RunsAfterTheLeaseInItsOwnScope()
        {
            await using WebApiFixture fixture = new(_database.Provider);

            await fixture.InitializeAsync();

            fixture.ConnectionStringSeenBySeed.Should().Be(FakeDatabase<ITestDatabaseProvider>.ConnectionString);
            fixture.SeedServices.Should().NotBeNull().And.NotBeSameAs(fixture.ServiceProvider);
        }

        [Fact]
        public async Task InitializeAsync_SingletonCapturingAScopedService_ThrowsAggregateException()
        {
            await using WebApiFixture fixture = new(_database.Provider)
            {
                Register = services => services.AddScoped<ScopedService>().AddSingleton<CapturingSingleton>()
            };

            Func<Task> act = async () => await fixture.InitializeAsync();

            await act.Should().ThrowAsync<AggregateException>();
        }

        [Fact]
        public async Task DisposeAsync_Initialized_StopsTheHostBeforeReleasingTheLease()
        {
            WebApiFixture fixture = new(_database.Provider)
            {
                Register = services => services.AddSingleton<IShutdownListener>(new RecordingShutdownListener(_database.Events))
            };
            await fixture.InitializeAsync();

            await fixture.DisposeAsync();

            // A minimal hosting application stops its host a second time, from app.Run
            _database.Events.Should().StartWith("host stopped").And.Contain(FakeDatabase<ITestDatabaseProvider>.LeaseReleased);
        }
    }
}
