using Hector.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL
{
    public static class PostgreSQLFixtureRunner
    {
        /// <summary>
        /// Runs a SQL fixture file in one transaction, with triggers and foreign-key checks suspended.
        /// </summary>
        public static Task ExecuteFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            SqlFixtureFile.ExecuteAsync
            (
                dao,
                filePath,
                suspendStatements: ["SET session_replication_role = 'replica';"],
                resumeStatements: ["SET session_replication_role = 'origin';"],
                // Comments and psql meta-commands
                skippedLinePrefixes: ["--", "\\"],
                cancellationToken
            );
    }
}
