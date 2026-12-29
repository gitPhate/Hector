using FluentAssertions;
using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared;

public abstract class FixtureRunnerIntegrationTestsBase
{
    protected abstract IFixtureOwnedDatabaseProvider CreateProvider(Func<string, CancellationToken, Task> prepare);

    protected abstract DbConnection CreateConnection(string connectionString);

    /// <summary>Leases an empty database holding the given schema and runs the test against a DAO of the provider.</summary>
    protected async Task RunWithDaoAsync(string[] schema, Func<IFixtureOwnedDatabaseProvider, IAsyncDao, Task> test)
    {
        await using IFixtureOwnedDatabaseProvider provider = CreateProvider(async (connectionString, _) =>
        {
            await using DbConnection connection = CreateConnection(connectionString);
            await connection.OpenAsync();

            foreach (string statement in schema)
            {
                await Sql.ExecuteAsync(connection, statement);
            }
        });
        await using TestDatabaseLease lease = await provider.AcquireAsync(true);

        ServiceCollection services = new();
        provider.AddAsyncDao(services, lease.ConnectionString);
        await using ServiceProvider serviceProvider = services.BuildServiceProvider();

        await test(provider, serviceProvider.GetRequiredService<IAsyncDao>());
    }

    // Not through the DAO: on Oracle its scalar cannot read a count as an int
    protected async Task<int> CountAsync(string connectionString, string table)
    {
        await using DbConnection connection = CreateConnection(connectionString);
        await connection.OpenAsync();

        return await Sql.CountAsync(connection, $"SELECT COUNT(*) FROM {table}");
    }

    [Fact]
    public Task ExecuteSqlFileAsync_ChildBeforeItsParent_InsertsBothRows() =>
        RunWithDaoAsync
        (
            [
                "CREATE TABLE parents (id int PRIMARY KEY)",
                "CREATE TABLE children (id int PRIMARY KEY, parent_id int NOT NULL, FOREIGN KEY (parent_id) REFERENCES parents (id))"
            ],
            async (provider, dao) =>
            {
                using TempFolder folder = new();
                string filePath = folder.WriteFile
                (
                    "fixture.sql",
                    "INSERT INTO children (id, parent_id) VALUES (1, 10);",
                    "INSERT INTO parents (id) VALUES (10);"
                );

                await provider.ExecuteSqlFileAsync(dao, filePath);

                (await CountAsync(dao.ConnectionString, "parents")).Should().Be(1);
                (await CountAsync(dao.ConnectionString, "children")).Should().Be(1);
            }
        );
}
