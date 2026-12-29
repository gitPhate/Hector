using Hector.Testing.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using System.Data.Common;
using System.Threading.Tasks;
using TestContext = Hector.Testing.Fixtures.TestContext;

namespace Hector.Data.Tests.Shared;

/// <summary>A class fixture: one Lease of the Test Database and the DAO of the provider's DI registration.</summary>
public abstract class DataDatabaseFixture(ITestDatabaseProvider databaseProvider)
    : BaseServiceFixture(new TestContext(), true, databaseProvider)
{
    public const string CustomSchema = "custom";

    public IAsyncDao Dao => ServiceProvider.GetRequiredService<IAsyncDao>();

    /// <summary>A plain connection, to arrange and verify without the DAO.</summary>
    public abstract DbConnection CreateConnection(string connectionString);

    /// <summary>A query returning, as an <c>int</c>, the id of the session that runs it.</summary>
    public abstract string SessionIdQuery { get; }

    public abstract string KillSessionStatement(int sessionId);

    /// <summary>Registers the provider's DAO with the given options.</summary>
    protected abstract void AddProviderAsyncDao(IServiceCollection services, AsyncDaoOptions options);

    public async Task<DbConnection> OpenConnectionAsync()
    {
        DbConnection connection = CreateConnection(Context.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Builds a DAO on the same Test Database with different options.</summary>
    public IAsyncDao NewDao(string schema, bool ignoreEscape = false, string? connectionString = null)
    {
        ServiceCollection services = new();
        AddProviderAsyncDao(services, new AsyncDaoOptions(connectionString ?? Context.ConnectionString, schema, ignoreEscape));

        return services.BuildServiceProvider().GetRequiredService<IAsyncDao>();
    }
}
