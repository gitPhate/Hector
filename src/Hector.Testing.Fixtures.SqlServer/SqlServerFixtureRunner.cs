using Hector.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer
{
    public static class SqlServerFixtureRunner
    {
        /// <summary>
        /// Runs a SQL fixture file in one transaction, with triggers and constraints suspended.
        /// Existing rows are validated against the constraints again afterwards.
        /// </summary>
        public static Task ExecuteFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            SqlFixtureFile.ExecuteAsync
            (
                dao,
                filePath,
                suspendStatements:
                [
                    "EXEC sp_MSforeachtable 'ALTER TABLE ? DISABLE TRIGGER ALL';",
                    "EXEC sp_MSforeachtable 'ALTER TABLE ? NOCHECK CONSTRAINT ALL';"
                ],
                resumeStatements:
                [
                    "EXEC sp_MSforeachtable 'ALTER TABLE ? WITH CHECK CHECK CONSTRAINT ALL';",
                    "EXEC sp_MSforeachtable 'ALTER TABLE ? ENABLE TRIGGER ALL';"
                ],
                skippedLinePrefixes: ["--"],
                cancellationToken
            );
    }
}
