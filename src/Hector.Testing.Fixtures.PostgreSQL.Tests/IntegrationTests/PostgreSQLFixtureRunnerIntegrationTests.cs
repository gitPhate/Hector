using Hector.Testing.Fixtures.Tests.Shared;
using Npgsql;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class PostgreSQLFixtureRunnerIntegrationTests : FixtureRunnerIntegrationTestsBase
    {
        protected override IFixtureOwnedDatabaseProvider CreateProvider(Func<string, CancellationToken, Task> prepare) =>
            new DedicatedPostgreSQLDatabaseProvider(new PostgreSQLDatabaseOptions("harness") { PrepareDatabaseAsync = prepare });

        protected override DbConnection CreateConnection(string connectionString) => new NpgsqlConnection(connectionString);
    }
}
