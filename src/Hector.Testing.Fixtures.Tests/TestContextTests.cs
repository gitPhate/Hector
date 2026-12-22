using FluentAssertions;
using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests
{
    public class TestContextTests
    {
        [Fact]
        public void ConfigureServices_BeforeALease_ThrowsInvalidOperationException()
        {
            Action act = () => new TestContext().ConfigureServices(new ServiceCollection());

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public async Task ConfigureServices_AfterALease_ReplacesTheDaoRegistrations()
        {
            FakeDatabase<ITestDatabaseProvider> database = new();
            TestContext context = new();
            await using PlainTestFixture fixture = new(context, database.Provider);
            await fixture.SetupAsync(Scopes.NewScope);

            ServiceCollection services = new();
            services.AddSingleton(new AsyncDaoOptions("Host=production", "public", false));
            services.AddSingleton(Substitute.For<IAsyncDaoHelper>());
            services.AddSingleton(Substitute.For<IDbConnectionFactory>());
            services.AddSingleton(Substitute.For<IAsyncDao>());
            services.AddSingleton("unrelated");

            context.ConfigureServices(services);

            // Left: the unrelated registration and the DAO added by the provider
            services.Select(x => x.ServiceType).Should().Equal(typeof(string), typeof(IAsyncDao));
            services.Last().ImplementationInstance.Should().BeSameAs(database.Dao);
            database.Provider.Received(1).AddAsyncDao(services, FakeDatabase<ITestDatabaseProvider>.ConnectionString);
        }

        [Fact]
        public void BuildAppConfigurations_ChangedResult_DoesNotReachTheContext()
        {
            TestContext context = new();
            context.Configuration["key"] = "value";

            var configurations = context.BuildAppConfigurations();
            configurations["key"] = "changed";
            configurations["other"] = "added";

            context.Configuration.Should().BeEquivalentTo(new System.Collections.Generic.Dictionary<string, string?> { ["key"] = "value" });
        }
    }
}
