using Hector.Testing.Fixtures.Tests.Shared;
using Microsoft.Data.SqlClient;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class SharedSqlServerTestServerIntegrationTests : SharedTestServerTestsBase
    {
        protected override ISharedTestServer CreateServer(Func<string, CancellationToken, Task> prepare) =>
            new TestServer(new SqlServerDatabaseOptions("harness") { PrepareDatabaseAsync = prepare });

        protected override DbConnection CreateConnection(string connectionString) => new SqlConnection(connectionString);

        protected override string GetDatabaseName(string connectionString) => new SqlConnectionStringBuilder(connectionString).InitialCatalog;

        protected override string CountDatabasesQuery => "SELECT COUNT(*) FROM sys.databases WHERE name = @name";
    }
}
