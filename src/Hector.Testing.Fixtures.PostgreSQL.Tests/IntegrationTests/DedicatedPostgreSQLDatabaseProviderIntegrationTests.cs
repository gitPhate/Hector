using FluentAssertions;
using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class DedicatedPostgreSQLDatabaseProviderIntegrationTests
    {
        [Fact]
        public async Task AcquireAsync_Empty_PreparesAndReturnsTheContainerDatabase()
        {
            string? preparedConnectionString = null;
            await using DedicatedPostgreSQLDatabaseProvider provider = new(new PostgreSQLDatabaseOptions("harness")
            {
                PrepareDatabaseAsync = (connectionString, _) =>
                {
                    preparedConnectionString = connectionString;
                    return Task.CompletedTask;
                }
            });

            await using TestDatabaseLease lease = await provider.AcquireAsync(true);

            lease.ConnectionString.Should().Be(preparedConnectionString);
            new NpgsqlConnectionStringBuilder(lease.ConnectionString).Database.Should().Be("harness");
        }

        [Fact]
        public async Task AddAsyncDao_LeasedDatabase_RegistersADaoQueryingIt()
        {
            await using DedicatedPostgreSQLDatabaseProvider provider = new(new PostgreSQLDatabaseOptions("harness"));
            await using TestDatabaseLease lease = await provider.AcquireAsync(true);
            ServiceCollection services = new();
            provider.AddAsyncDao(services, lease.ConnectionString);
            await using ServiceProvider serviceProvider = services.BuildServiceProvider();

            string? databaseName = await serviceProvider.GetRequiredService<IAsyncDao>().ExecuteScalarAsync<string>("SELECT current_database()::text");

            databaseName.Should().Be("harness");
        }

        [Fact]
        public async Task AcquireAsync_DumpWithoutADumpFile_ThrowsInvalidOperationException()
        {
            await using DedicatedPostgreSQLDatabaseProvider provider = new(new PostgreSQLDatabaseOptions("harness"));

            Func<Task> act = () => provider.AcquireAsync(false);

            await act.Should().ThrowAsync<InvalidOperationException>();
        }
    }
}
