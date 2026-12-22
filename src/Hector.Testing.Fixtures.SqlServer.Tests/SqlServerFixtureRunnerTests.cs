using Hector.Data;
using Hector.Testing.Fixtures.Tests.Shared;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer.Tests
{
    public class SqlServerFixtureRunnerTests : FixtureRunnerTestsBase
    {
        protected override string[] SuspendStatements =>
        [
            "EXEC sp_MSforeachtable 'ALTER TABLE ? DISABLE TRIGGER ALL';",
            "EXEC sp_MSforeachtable 'ALTER TABLE ? NOCHECK CONSTRAINT ALL';"
        ];

        protected override string[] ResumeStatements =>
        [
            "EXEC sp_MSforeachtable 'ALTER TABLE ? WITH CHECK CHECK CONSTRAINT ALL';",
            "EXEC sp_MSforeachtable 'ALTER TABLE ? ENABLE TRIGGER ALL';"
        ];

        protected override Task ExecuteFileAsync(IAsyncDao dao, string filePath) => SqlServerFixtureRunner.ExecuteFileAsync(dao, filePath);
    }
}
