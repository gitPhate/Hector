using Hector.Testing.Fixtures.Tests.Shared;
using Npgsql;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class SharedPostgreSQLTestServerIntegrationTests : SharedTestServerTestsBase
    {
        protected override ISharedTestServer CreateServer(Func<string, CancellationToken, Task> prepare) =>
            new TestServer(new PostgreSQLDatabaseOptions("harness") { PrepareDatabaseAsync = prepare });

        protected override DbConnection CreateConnection(string connectionString) => new NpgsqlConnection(connectionString);

        protected override string GetDatabaseName(string connectionString) => new NpgsqlConnectionStringBuilder(connectionString).Database!;

        protected override string CountDatabasesQuery => "SELECT COUNT(*) FROM pg_database WHERE datname = @name";
    }
}
