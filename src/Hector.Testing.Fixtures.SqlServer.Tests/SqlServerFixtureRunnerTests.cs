using Hector.Data;
using Hector.Testing.Fixtures.Tests.Shared;
using NSubstitute;
using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer.Tests;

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

    [Fact]
    public async Task ExecuteFileAsync_File_RunsInOneTransactionAndNothingOutsideIt()
    {
        await RunAsync("DELETE FROM a;");

        await Dao.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>());
        await Dao.DidNotReceiveWithAnyArgs().ExecuteNonQueryAsync(default(string)!);
    }
}
