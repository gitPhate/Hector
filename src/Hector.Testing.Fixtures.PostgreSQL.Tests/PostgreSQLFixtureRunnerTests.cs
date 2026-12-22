using FluentAssertions;
using Hector.Data;
using Hector.Testing.Fixtures.Tests.Shared;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests
{
    public class PostgreSQLFixtureRunnerTests : FixtureRunnerTestsBase
    {
        protected override string[] SuspendStatements => ["SET session_replication_role = 'replica';"];
        protected override string[] ResumeStatements => ["SET session_replication_role = 'origin';"];

        protected override Task ExecuteFileAsync(IAsyncDao dao, string filePath) => PostgreSQLFixtureRunner.ExecuteFileAsync(dao, filePath);

        [Fact]
        public async Task ExecuteFileAsync_PsqlMetaCommands_AreSkipped()
        {
            string[] statements = await RunAsync("\\connect harness", "DELETE FROM a;", "\\.");

            statements.Should().Equal("DELETE FROM a;");
        }
    }
}
