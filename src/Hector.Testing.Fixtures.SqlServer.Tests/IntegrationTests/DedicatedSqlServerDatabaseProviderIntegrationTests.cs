using FluentAssertions;
using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using System;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class DedicatedSqlServerDatabaseProviderIntegrationTests
    {
        [Fact]
        public async Task AcquireAsync_Empty_PreparesAndReturnsTheContainerDatabase()
        {
            string? preparedConnectionString = null;
            await using DedicatedSqlServerDatabaseProvider provider = new(new SqlServerDatabaseOptions("harness")
            {
                PrepareDatabaseAsync = (connectionString, _) =>
                {
                    preparedConnectionString = connectionString;
                    return Task.CompletedTask;
                }
            });

            await using TestDatabaseLease lease = await provider.AcquireAsync(true);

            lease.ConnectionString.Should().Be(preparedConnectionString);
            new SqlConnectionStringBuilder(lease.ConnectionString).InitialCatalog.Should().Be("harness");
        }

        [Fact]
        public async Task AddAsyncDao_LeasedDatabase_RegistersADaoQueryingIt()
        {
            await using DedicatedSqlServerDatabaseProvider provider = new(new SqlServerDatabaseOptions("harness"));
            await using TestDatabaseLease lease = await provider.AcquireAsync(true);
            ServiceCollection services = new();
            provider.AddAsyncDao(services, lease.ConnectionString);
            await using ServiceProvider serviceProvider = services.BuildServiceProvider();

            string? databaseName = await serviceProvider.GetRequiredService<IAsyncDao>().ExecuteScalarAsync<string>("SELECT DB_NAME()");

            databaseName.Should().Be("harness");
        }

        [Fact]
        public async Task AcquireAsync_DumpWithoutADumpFile_ThrowsInvalidOperationException()
        {
            await using DedicatedSqlServerDatabaseProvider provider = new(new SqlServerDatabaseOptions("harness"));

            Func<Task> act = () => provider.AcquireAsync(false);

            await act.Should().ThrowAsync<InvalidOperationException>();
        }
    }
}
