using FluentAssertions;
using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    public abstract class SharedTestServerTestsBase
    {
        private const string CreateItems = "CREATE TABLE items (id int)";
        private const string CountItems = "SELECT COUNT(*) FROM items";

        protected abstract ISharedTestServer CreateServer(Func<string, CancellationToken, Task> prepare);

        protected abstract DbConnection CreateConnection(string connectionString);

        protected abstract string GetDatabaseName(string connectionString);

        /// <summary>Counts the databases named <c>@name</c>.</summary>
        protected abstract string CountDatabasesQuery { get; }

        private async Task<DbConnection> OpenAsync(string connectionString)
        {
            DbConnection connection = CreateConnection(connectionString);
            await connection.OpenAsync();

            return connection;
        }

        private async Task CreateItemsAsync(string connectionString)
        {
            await using DbConnection connection = await OpenAsync(connectionString);
            await Sql.ExecuteAsync(connection, CreateItems);
        }

        [Fact]
        public async Task AcquireAsync_Concurrently_HandsOutIsolatedDatabasesFromOneTemplate()
        {
            int preparations = 0;
            await using ISharedTestServer server = CreateServer(async (connectionString, _) =>
            {
                Interlocked.Increment(ref preparations);
                await CreateItemsAsync(connectionString);
            });

            TestDatabaseLease[] leases = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => server.AcquireAsync(true)));
            await using (DbConnection first = await OpenAsync(leases[0].ConnectionString))
            {
                await Sql.ExecuteAsync(first, "INSERT INTO items (id) VALUES (1)");
            }

            await using DbConnection second = await OpenAsync(leases[1].ConnectionString);

            preparations.Should().Be(1);
            leases.Select(x => GetDatabaseName(x.ConnectionString)).Should().OnlyHaveUniqueItems();
            (await Sql.CountAsync(second, CountItems)).Should().Be(0);
        }

        [Fact]
        public async Task DisposeLease_WithAnOpenSession_DropsTheDatabase()
        {
            await using ISharedTestServer server = CreateServer((_, _) => Task.CompletedTask);
            TestDatabaseLease observer = await server.AcquireAsync(true);
            TestDatabaseLease lease = await server.AcquireAsync(true);
            await using DbConnection session = await OpenAsync(lease.ConnectionString);

            await lease.DisposeAsync();

            await using DbConnection connection = await OpenAsync(observer.ConnectionString);
            int databases = await Sql.CountAsync(connection, CountDatabasesQuery, ("@name", GetDatabaseName(lease.ConnectionString)));
            databases.Should().Be(0);
        }

        [Fact]
        public async Task AcquireAsync_DumpWithoutADumpFile_ThrowsAndStillServesEmptyDatabases()
        {
            await using ISharedTestServer server = CreateServer((_, _) => Task.CompletedTask);

            Func<Task> act = () => server.AcquireAsync(false);

            await act.Should().ThrowAsync<InvalidOperationException>();
            await using TestDatabaseLease lease = await server.AcquireAsync(true);
            await using DbConnection connection = await OpenAsync(lease.ConnectionString);
            (await Sql.CountAsync(connection, "SELECT 1")).Should().Be(1);
        }

        [Fact]
        public async Task AcquireAsync_AfterAFailedPreparation_RebuildsTheTemplateFromScratch()
        {
            int preparations = 0;
            await using ISharedTestServer server = CreateServer(async (connectionString, _) =>
            {
                // Fails on "already exists" if the half-built template survived
                await CreateItemsAsync(connectionString);

                if (++preparations == 1)
                {
                    throw new NotSupportedException("preparation failed");
                }
            });
            Func<Task> act = () => server.AcquireAsync(true);
            await act.Should().ThrowAsync<NotSupportedException>();

            await using TestDatabaseLease lease = await server.AcquireAsync(true);

            preparations.Should().Be(2);
        }

        [Fact]
        public async Task DisposeAsync_NeverUsed_DoesNotThrow()
        {
            ISharedTestServer server = CreateServer((_, _) => Task.CompletedTask);

            Func<Task> act = async () => await server.DisposeAsync();

            await act.Should().NotThrowAsync();
        }
    }
}
