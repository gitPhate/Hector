using Hector.Data;
using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle;

public static class OracleFixtureRunner
{
    private const string ForeignKeys = "SELECT table_name, constraint_name FROM user_constraints WHERE constraint_type = 'R' AND table_name NOT LIKE 'BIN$%'";
    private const string Triggers = "SELECT trigger_name FROM user_triggers WHERE base_object_type = 'TABLE' AND table_name NOT LIKE 'BIN$%'";
    private const string AlterForeignKey = "'ALTER TABLE \"' || k.table_name || '\" {0} CONSTRAINT \"' || k.constraint_name || '\"'";

    private static readonly string[] SuspendStatements =
    [
        $"BEGIN FOR t IN ({Triggers}) LOOP EXECUTE IMMEDIATE 'ALTER TRIGGER \"' || t.trigger_name || '\" DISABLE'; END LOOP; END;",
        $"BEGIN FOR k IN ({ForeignKeys}) LOOP EXECUTE IMMEDIATE {string.Format(AlterForeignKey, "DISABLE")}; END LOOP; END;"
    ];

    // Every key and trigger is enabled before the first failure is reported
    private static readonly string[] ResumeStatements =
    [
        $"DECLARE failure VARCHAR2(2000); BEGIN FOR k IN ({ForeignKeys}) LOOP " +
        $"BEGIN EXECUTE IMMEDIATE {string.Format(AlterForeignKey, "ENABLE")}; " +
        "EXCEPTION WHEN OTHERS THEN failure := NVL(failure, SUBSTR(SQLERRM, 1, 2000)); END; END LOOP; " +
        "IF failure IS NOT NULL THEN RAISE_APPLICATION_ERROR(-20000, failure); END IF; END;",
        $"BEGIN FOR t IN ({Triggers}) LOOP EXECUTE IMMEDIATE 'ALTER TRIGGER \"' || t.trigger_name || '\" ENABLE'; END LOOP; END;"
    ];

    /// <summary>
    /// Runs a SQL fixture file in one transaction, with the triggers and foreign keys of the user suspended.
    /// Suspending them is DDL, which Oracle commits: it happens outside the transaction. Rows breaking a foreign key
    /// are therefore already committed when the key is enabled again: they stay, the key stays disabled and the
    /// error is thrown.
    /// </summary>
    public static async Task ExecuteFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dao);

        // The driver rejects the terminator
        string[] statements =
            (await SqlFixtureFile.ReadStatementsAsync(filePath, ["--"], cancellationToken).ConfigureAwait(false))
            .Select(x => x.TrimEnd(';'))
            .ToArray();

        try
        {
            foreach (string statement in SuspendStatements)
            {
                await dao.ExecuteNonQueryAsync(statement, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            await SqlFixtureFile.RunInTransactionAsync(dao, statements, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await ResumeAsync(dao).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Best effort: the original exception is the one to report
            }

            throw;
        }

        await ResumeAsync(dao).ConfigureAwait(false);
    }

    // Not cancellable: a cancelled run must not leave the keys and triggers disabled
    private static async Task ResumeAsync(IAsyncDao dao)
    {
        Exception? failure = null;

        foreach (string statement in ResumeStatements)
        {
            try
            {
                await dao.ExecuteNonQueryAsync(statement, cancellationToken: CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                failure ??= e;
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }
}
