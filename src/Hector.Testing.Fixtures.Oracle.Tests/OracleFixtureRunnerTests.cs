using FluentAssertions;
using Hector.Data;
using Hector.Data.Queries;
using Hector.Testing.Fixtures.Tests.Shared;
using NSubstitute;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle.Tests;

public class OracleFixtureRunnerTests : FixtureRunnerTestsBase
{
    private const string ForeignKeys = "SELECT table_name, constraint_name FROM user_constraints WHERE constraint_type = 'R' AND table_name NOT LIKE 'BIN$%'";
    private const string Triggers = "SELECT trigger_name FROM user_triggers WHERE base_object_type = 'TABLE' AND table_name NOT LIKE 'BIN$%'";

    protected override string[] SuspendStatements =>
    [
        $"BEGIN FOR t IN ({Triggers}) LOOP EXECUTE IMMEDIATE 'ALTER TRIGGER \"' || t.trigger_name || '\" DISABLE'; END LOOP; END;",
        $"BEGIN FOR k IN ({ForeignKeys}) LOOP EXECUTE IMMEDIATE 'ALTER TABLE \"' || k.table_name || '\" DISABLE CONSTRAINT \"' || k.constraint_name || '\"'; END LOOP; END;"
    ];

    protected override string[] ResumeStatements =>
    [
        $"DECLARE failure VARCHAR2(2000); BEGIN FOR k IN ({ForeignKeys}) LOOP " +
        "BEGIN EXECUTE IMMEDIATE 'ALTER TABLE \"' || k.table_name || '\" ENABLE CONSTRAINT \"' || k.constraint_name || '\"'; " +
        "EXCEPTION WHEN OTHERS THEN failure := NVL(failure, SUBSTR(SQLERRM, 1, 2000)); END; END LOOP; " +
        "IF failure IS NOT NULL THEN RAISE_APPLICATION_ERROR(-20000, failure); END IF; END;",
        $"BEGIN FOR t IN ({Triggers}) LOOP EXECUTE IMMEDIATE 'ALTER TRIGGER \"' || t.trigger_name || '\" ENABLE'; END LOOP; END;"
    ];

    protected override string Sent(string statement) => statement.TrimEnd(';');

    protected override Task ExecuteFileAsync(IAsyncDao dao, string filePath) => OracleFixtureRunner.ExecuteFileAsync(dao, filePath);

    [Fact]
    public async Task ExecuteFileAsync_File_RunsInOneTransactionAndTheDdlOutsideIt()
    {
        await RunAsync("DELETE FROM a;");

        await Dao.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>());
        Dao.ReceivedCalls()
            .Where(x => x.GetMethodInfo().Name == nameof(IAsyncDao.ExecuteNonQueryAsync))
            .Select(x => (string)x.GetArguments()[0]!)
            .Should()
            .Equal([.. SuspendStatements, .. ResumeStatements]);
    }

    [Fact]
    public async Task ExecuteFileAsync_FailingFile_StillResumesTheKeysAndTriggers()
    {
        Dao
            .ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new NotSupportedException("file failed")));

        Func<Task> act = () => RunAsync("DELETE FROM a;");

        await act.Should().ThrowAsync<NotSupportedException>();
        Executed.Should().EndWith(ResumeStatements);
    }
}
