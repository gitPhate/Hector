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

    /// <summary>The schema of the options that reaches <see cref="CustomSchema"/>, as the database stores it.</summary>
    public virtual string CustomSchemaName => CustomSchema;

    /// <summary>Kills a server session, so that nothing more can run on it.</summary>
    public virtual async Task KillSessionAsync(int sessionId)
    {
        await using DbConnection connection = await OpenConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = KillSessionStatement(sessionId);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A connection string that no connection can be opened with.</summary>
    public virtual string UnreachableConnectionString
    {
        get
        {
            DbConnectionStringBuilder builder = new() { ConnectionString = Context.ConnectionString };
            builder["Database"] = "missing_database";

            return builder.ConnectionString;
        }
    }

    /// <summary>One command text running both statements.</summary>
    public virtual string Batch(string first, string second) => $"{first}; {second};";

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
