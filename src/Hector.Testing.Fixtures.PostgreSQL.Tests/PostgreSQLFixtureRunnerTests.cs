using FluentAssertions;
using Hector.Data;
using Hector.Testing.Fixtures.Tests.Shared;
using NSubstitute;
using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL.Tests;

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

    [Fact]
    public async Task ExecuteFileAsync_File_RunsInOneTransactionAndNothingOutsideIt()
    {
        await RunAsync("DELETE FROM a;");

        await Dao.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>());
        await Dao.DidNotReceiveWithAnyArgs().ExecuteNonQueryAsync(default(string)!);
    }
}
