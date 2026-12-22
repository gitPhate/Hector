using FluentAssertions;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    public abstract class DumpRestoreIntegrationTestsBase
    {
        private const string CountItems = "SELECT COUNT(*) FROM items";

        protected abstract ISharedTestServer CreateServer(Func<string, CancellationToken, Task>? prepare);

        protected abstract IFixtureOwnedDatabaseProvider CreateDedicatedProvider();

        protected abstract DbConnection CreateConnection(string connectionString);

        private async Task<int> CountItemsAsync(string connectionString)
        {
            await using DbConnection connection = CreateConnection(connectionString);
            await connection.OpenAsync();

            return await Sql.CountAsync(connection, CountItems);
        }

        [Fact]
        public async Task AcquireAsync_SharedServerDump_ReturnsIsolatedDatabasesHoldingItsRows()
        {
            await using ISharedTestServer server = CreateServer(null);
            await using TestDatabaseLease first = await server.AcquireAsync(false);
            await using TestDatabaseLease second = await server.AcquireAsync(false);

            await using (DbConnection connection = CreateConnection(first.ConnectionString))
            {
                await connection.OpenAsync();
                await Sql.ExecuteAsync(connection, "INSERT INTO items (id) VALUES (2)");
            }

            (await CountItemsAsync(first.ConnectionString)).Should().Be(2);
            (await CountItemsAsync(second.ConnectionString)).Should().Be(1);
        }

        [Fact]
        public async Task AcquireAsync_SharedServerDump_PreparesAfterTheRestore()
        {
            int itemsSeenByPreparation = 0;
            await using ISharedTestServer server = CreateServer(async (connectionString, _) =>
                itemsSeenByPreparation = await CountItemsAsync(connectionString));

            await using TestDatabaseLease lease = await server.AcquireAsync(false);

            itemsSeenByPreparation.Should().Be(1);
        }

        [Fact]
        public async Task AcquireAsync_DedicatedProviderDump_ReturnsTheDatabaseHoldingItsRows()
        {
            await using IFixtureOwnedDatabaseProvider provider = CreateDedicatedProvider();

            await using TestDatabaseLease lease = await provider.AcquireAsync(false);

            (await CountItemsAsync(lease.ConnectionString)).Should().Be(1);
        }
    }
}
