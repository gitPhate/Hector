using Hector.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures;

/// <summary>Runs a SQL fixture file in one transaction; shared by the providers' fixture runners.</summary>
internal static class SqlFixtureFile
{
    public static async Task ExecuteAsync
    (
        IAsyncDao dao,
        string filePath,
        string[] suspendStatements,
        string[] resumeStatements,
        string[] skippedLinePrefixes,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(dao);

        string[] fileStatements = await ReadStatementsAsync(filePath, skippedLinePrefixes, cancellationToken).ConfigureAwait(false);

        await RunInTransactionAsync(dao, [.. suspendStatements, .. fileStatements, .. resumeStatements], cancellationToken).ConfigureAwait(false);
    }

    public static async Task<string[]> ReadStatementsAsync(string filePath, string[] skippedLinePrefixes, CancellationToken cancellationToken)
    {
        string[] lines = await File.ReadAllLinesAsync(filePath, cancellationToken).ConfigureAwait(false);

        return Split(lines, skippedLinePrefixes).ToArray();
    }

    public static Task RunInTransactionAsync(IAsyncDao dao, string[] statements, CancellationToken cancellationToken) =>
        dao
            .ExecuteInTransactionAsync
            (
                async transactionDao =>
                {
                    foreach (string statement in statements)
                    {
                        await transactionDao.ExecuteNonQueryAsync(statement, cancellationToken: cancellationToken).ConfigureAwait(false);
                    }
                },
                cancellationToken: cancellationToken
            );

    private static IEnumerable<string> Split(string[] lines, string[] skippedLinePrefixes)
    {
        StringBuilder statement = new();

        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line) || skippedLinePrefixes.Any(x => line.StartsWith(x, StringComparison.Ordinal)))
            {
                continue;
            }

            statement.AppendLine(line);

            if (line.TrimEnd().EndsWith(';'))
            {
                yield return statement.ToString().Trim();
                statement.Clear();
            }
        }

        // The last statement may lack its terminator, as psql accepts at end of file
        if (statement.Length > 0)
        {
            yield return statement.ToString().Trim();
        }
    }
}
