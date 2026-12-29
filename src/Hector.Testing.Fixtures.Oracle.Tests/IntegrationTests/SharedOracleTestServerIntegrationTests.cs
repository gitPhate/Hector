using FluentAssertions;
using Hector.Testing.Fixtures.Tests.Shared;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class SharedOracleTestServerIntegrationTests : SharedTestServerTestsBase
{
    private const int Places = 13;

    // Longer than a clone takes: an acquisition that does not wait for a place has completed by then
    private static readonly TimeSpan LongerThanAClone = TimeSpan.FromSeconds(30);

    protected override ISharedTestServer CreateServer(Func<string, CancellationToken, Task> prepare) =>
        new TestServer(new OracleDatabaseOptions("harness") { PrepareDatabaseAsync = prepare });

    protected override DbConnection CreateConnection(string connectionString) => new OracleConnection(connectionString);

    protected override string GetDatabaseName(string connectionString) =>
        new OracleConnectionStringBuilder(connectionString).DataSource.Split('/')[^1];

    protected override string CountDatabasesQuery => "SELECT COUNT(*) FROM v$pdbs WHERE name = UPPER(:name)";

    // A pluggable database sees only itself: the count is made from the root container
    protected override string GetObserverConnectionString(TestDatabaseLease observer)
    {
        OracleConnectionStringBuilder builder = new(observer.ConnectionString);
        builder.DataSource = $"{builder.DataSource.Split('/')[0]}/FREE";
        builder.UserID = "SYS";
        builder.DBAPrivilege = "SYSDBA";

        return builder.ConnectionString;
    }

    private static Task<TestDatabaseLease[]> AcquireEveryPlaceAsync(ISharedTestServer server) =>
        Task.WhenAll(Enumerable.Range(0, Places).Select(_ => server.AcquireAsync(true)));

    [Fact]
    public async Task AcquireAsync_EveryPlaceTaken_CompletesOnceALeaseIsReleased()
    {
        await using ISharedTestServer server = CreateServer((_, _) => Task.CompletedTask);
        TestDatabaseLease[] leases = await AcquireEveryPlaceAsync(server);

        Task<TestDatabaseLease> waiting = server.AcquireAsync(true);
        await Task.Delay(LongerThanAClone);
        bool completedWhileFull = waiting.IsCompleted;
        await leases[0].DisposeAsync();
        await using TestDatabaseLease lease = await waiting;

        completedWhileFull.Should().BeFalse();
    }

    [Fact]
    public async Task AcquireAsync_CancelledWait_ThrowsAndLosesNoPlace()
    {
        await using ISharedTestServer server = CreateServer((_, _) => Task.CompletedTask);
        TestDatabaseLease[] leases = await AcquireEveryPlaceAsync(server);
        using CancellationTokenSource cancellation = new(LongerThanAClone);

        Func<Task> act = () => server.AcquireAsync(true, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        await leases[0].DisposeAsync();
        await using TestDatabaseLease lease = await server.AcquireAsync(true);
    }
}
