using FluentAssertions;
using Hector.Data;
using Hector.Data.Queries;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared;

public abstract class FixtureRunnerTestsBase : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _executed = [];
    private readonly ITransactionalAsyncDao _transactionDao = Substitute.For<ITransactionalAsyncDao>();

    /// <summary>The DAO given to the runner; what it runs is recorded with what its transaction runs.</summary>
    protected IAsyncDao Dao { get; } = Substitute.For<IAsyncDao>();

    protected string[] Executed => _executed.ToArray();

    protected abstract string[] SuspendStatements { get; }
    protected abstract string[] ResumeStatements { get; }

    protected abstract Task ExecuteFileAsync(IAsyncDao dao, string filePath);

    /// <summary>How the runner sends a statement of the file ending with <c>;</c>.</summary>
    protected virtual string Sent(string statement) => statement;

    protected FixtureRunnerTestsBase()
    {
        _transactionDao
            .ExecuteNonQueryAsync(Arg.Any<string>(), Arg.Any<SqlParameter[]?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _executed.Add(call.ArgAt<string>(0));
                return Task.FromResult(0);
            });

        Dao
            .ExecuteNonQueryAsync(Arg.Any<string>(), Arg.Any<SqlParameter[]?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _executed.Add(call.ArgAt<string>(0));
                return Task.FromResult(0);
            });

        Dao
            .ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<ITransactionalAsyncDao, Task>>()(_transactionDao));
    }

    /// <summary>Runs the lines as a fixture file and returns what ran between the suspend and resume statements.</summary>
    protected async Task<string[]> RunAsync(params string[] lines)
    {
        await ExecuteFileAsync(Dao, _folder.WriteFile("fixture.sql", lines));

        _executed.Should().StartWith(SuspendStatements).And.EndWith(ResumeStatements);

        return _executed.GetRange(SuspendStatements.Length, _executed.Count - SuspendStatements.Length - ResumeStatements.Length).ToArray();
    }

    [Fact]
    public async Task ExecuteFileAsync_Statements_RunInOrderBetweenSuspendAndResume()
    {
        string[] statements = await RunAsync("INSERT INTO a VALUES (1);", "INSERT INTO b VALUES (2);");

        statements.Should().Equal(Sent("INSERT INTO a VALUES (1);"), Sent("INSERT INTO b VALUES (2);"));
    }

    [Fact]
    public async Task ExecuteFileAsync_MultiLineStatement_IsJoinedUpToTheSemicolon()
    {
        string[] statements = await RunAsync("INSERT INTO a", "VALUES (1);  ");

        statements.Should().Equal(Sent($"INSERT INTO a{Environment.NewLine}VALUES (1);"));
    }

    [Fact]
    public async Task ExecuteFileAsync_CommentsAndBlankLines_AreSkipped()
    {
        string[] statements = await RunAsync("-- a comment;", "", "   ", "DELETE FROM a;", "-- trailing comment");

        statements.Should().Equal(Sent("DELETE FROM a;"));
    }

    [Fact]
    public async Task ExecuteFileAsync_LastStatementWithoutSemicolon_IsExecuted()
    {
        string[] statements = await RunAsync("DELETE FROM a;", "DELETE FROM b");

        statements.Should().Equal(Sent("DELETE FROM a;"), "DELETE FROM b");
    }

    [Fact]
    public async Task ExecuteFileAsync_FailingStatement_PropagatesItsException()
    {
        _transactionDao
            .ExecuteNonQueryAsync(Sent("BOOM;"), Arg.Any<SqlParameter[]?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<Task<int>>(_ => throw new NotSupportedException("statement failed"));

        Func<Task> act = () => RunAsync("BOOM;");

        await act.Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public async Task ExecuteFileAsync_NullDao_ThrowsArgumentNullException()
    {
        Func<Task> act = () => ExecuteFileAsync(null!, _folder.WriteFile("fixture.sql"));

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        _folder.Dispose();
    }
}
