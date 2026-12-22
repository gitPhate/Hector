using FluentAssertions;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests
{
    public class BaseTestFixtureTests
    {
        private readonly FakeDatabase<ITestDatabaseProvider> _database = new();

        private PlainTestFixture NewFixture() => new(new TestContext(), _database.Provider);

        [Fact]
        public async Task SetupAsync_Seeding_SeesTheLeasedConnectionString()
        {
            await using PlainTestFixture fixture = NewFixture();

            await fixture.SetupAsync(Scopes.NewScope);

            fixture.ConnectionStringSeenBySeed.Should().Be(FakeDatabase<ITestDatabaseProvider>.ConnectionString);
        }

        [Fact]
        public async Task SetupAsync_Hooks_SeedRunsBeforeSetup()
        {
            await using PlainTestFixture fixture = NewFixture();

            await fixture.SetupAsync(Scopes.NewScope);

            fixture.Hooks.Should().Equal("seed", "setup");
        }

        [Fact]
        public async Task SetupAsync_SecondCall_ThrowsInvalidOperationExceptionAndLeasesOnce()
        {
            await using PlainTestFixture fixture = NewFixture();
            await fixture.SetupAsync(Scopes.NewScope);

            Func<Task> act = async () => await fixture.SetupAsync(Scopes.NewScope);

            await act.Should().ThrowAsync<InvalidOperationException>();
            await _database.Provider.Received(1).AcquireAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SetupAsync_AfterAFailedCall_ThrowsInvalidOperationExceptionAndDisposeReleasesTheLease()
        {
            PlainTestFixture fixture = new(new TestContext(), _database.Provider) { FailSeeding = true };
            Func<Task> act = async () => await fixture.SetupAsync(Scopes.NewScope);
            await act.Should().ThrowAsync<NotSupportedException>();

            await act.Should().ThrowAsync<InvalidOperationException>();
            await fixture.DisposeAsync();

            await _database.Provider.Received(1).AcquireAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>());
            _database.Events.Should().Equal(FakeDatabase<ITestDatabaseProvider>.LeaseReleased);
        }

        [Fact]
        public async Task BuildAppConfigurations_ExtraKey_OverridesTheContextValue()
        {
            await using PlainTestFixture fixture = NewFixture();
            fixture.Context.Configuration["kept"] = "context";
            fixture.Context.Configuration["overridden"] = "context";
            fixture.Extra["overridden"] = "extra";

            fixture.AppConfigurations.Should().Equal(new Dictionary<string, string?> { ["kept"] = "context", ["overridden"] = "extra" });
        }

        [Fact]
        public async Task DisposeAsync_CalledTwice_ReleasesTheLeaseOnce()
        {
            PlainTestFixture fixture = NewFixture();
            await fixture.SetupAsync(Scopes.NewScope);

            await fixture.DisposeAsync();
            await fixture.DisposeAsync();

            _database.Events.Should().Equal(FakeDatabase<ITestDatabaseProvider>.LeaseReleased);
        }

        [Fact]
        public async Task DisposeAsync_FixtureOwnedProvider_DisposesIt()
        {
            FakeDatabase<IFixtureOwnedDatabaseProvider> database = new();
            PlainTestFixture fixture = new(new TestContext(), database.Provider);
            await fixture.SetupAsync(Scopes.NewScope);

            await fixture.DisposeAsync();

            await database.Provider.Received(1).DisposeAsync();
        }

        [Fact]
        public async Task DisposeAsync_PlainAsyncDisposableProvider_LeavesItAlone()
        {
            FakeDatabase<ITestDatabaseProvider> database = new(typeof(IAsyncDisposable));
            PlainTestFixture fixture = new(new TestContext(), database.Provider);
            await fixture.SetupAsync(Scopes.NewScope);

            await fixture.DisposeAsync();

            await ((IAsyncDisposable)database.Provider).DidNotReceive().DisposeAsync();
        }

        [Fact]
        public async Task DisposeAsync_BeforeSetup_DoesNotThrow()
        {
            PlainTestFixture fixture = NewFixture();

            Func<Task> act = async () => await fixture.DisposeAsync();

            await act.Should().NotThrowAsync();
        }

        [Fact]
        public void Constructor_NullContext_ThrowsArgumentNullException()
        {
            Action act = () => _ = new PlainTestFixture(null!, _database.Provider);

            act.Should().Throw<ArgumentNullException>().WithParameterName("context");
        }

        [Fact]
        public void Constructor_NullProvider_ThrowsArgumentNullException()
        {
            Action act = () => _ = new PlainTestFixture(new TestContext(), null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("databaseProvider");
        }
    }
}
