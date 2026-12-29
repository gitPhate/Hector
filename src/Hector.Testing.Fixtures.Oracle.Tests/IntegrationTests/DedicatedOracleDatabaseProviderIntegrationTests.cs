using FluentAssertions;
using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class DedicatedOracleDatabaseProviderIntegrationTests
{
    [Fact]
    public async Task AcquireAsync_Empty_PreparesAndReturnsTheContainerDatabase()
    {
        string? preparedConnectionString = null;
        await using DedicatedOracleDatabaseProvider provider = new(new OracleDatabaseOptions("harness")
        {
            PrepareDatabaseAsync = (connectionString, _) =>
            {
                preparedConnectionString = connectionString;
                return Task.CompletedTask;
            }
        });

        await using TestDatabaseLease lease = await provider.AcquireAsync(true);

        lease.ConnectionString.Should().Be(preparedConnectionString);
        new OracleConnectionStringBuilder(lease.ConnectionString).DataSource.Should().EndWith("/harness");
    }

    [Fact]
    public async Task AddAsyncDao_LeasedDatabase_RegistersADaoQueryingIt()
    {
        await using DedicatedOracleDatabaseProvider provider = new(new OracleDatabaseOptions("harness"));
        await using TestDatabaseLease lease = await provider.AcquireAsync(true);
        ServiceCollection services = new();
        provider.AddAsyncDao(services, lease.ConnectionString);
        await using ServiceProvider serviceProvider = services.BuildServiceProvider();

        string? databaseName = await serviceProvider.GetRequiredService<IAsyncDao>().ExecuteScalarAsync<string>("SELECT SYS_CONTEXT('USERENV', 'CON_NAME') FROM dual");

        databaseName.Should().BeEquivalentTo("harness");
    }

    [Fact]
    public async Task AcquireAsync_DumpWithoutADumpFile_ThrowsInvalidOperationException()
    {
        await using DedicatedOracleDatabaseProvider provider = new(new OracleDatabaseOptions("harness"));

        Func<Task> act = () => provider.AcquireAsync(false);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
