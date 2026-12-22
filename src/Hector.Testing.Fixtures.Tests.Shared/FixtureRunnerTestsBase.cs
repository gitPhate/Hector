using FluentAssertions;
using Hector.Data;
using Hector.Data.Queries;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    public abstract class FixtureRunnerTestsBase : IDisposable
    {
        private readonly TempFolder _folder = new();
        private readonly List<string> _executed = [];
        private readonly IAsyncDao _dao = Substitute.For<IAsyncDao>();
        private readonly ITransactionalAsyncDao _transactionDao = Substitute.For<ITransactionalAsyncDao>();

        protected abstract string[] SuspendStatements { get; }
        protected abstract string[] ResumeStatements { get; }

        protected abstract Task ExecuteFileAsync(IAsyncDao dao, string filePath);

        protected FixtureRunnerTestsBase()
        {
            _transactionDao
                .ExecuteNonQueryAsync(Arg.Any<string>(), Arg.Any<SqlParameter[]?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    _executed.Add(call.ArgAt<string>(0));
                    return Task.FromResult(0);
                });

            _dao
                .ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>())
                .Returns(call => call.Arg<Func<ITransactionalAsyncDao, Task>>()(_transactionDao));
        }

        /// <summary>Runs the lines as a fixture file and returns what ran between the suspend and resume statements.</summary>
        protected async Task<string[]> RunAsync(params string[] lines)
        {
            await ExecuteFileAsync(_dao, _folder.WriteFile("fixture.sql", lines));

            _executed.Should().StartWith(SuspendStatements).And.EndWith(ResumeStatements);

            return _executed.GetRange(SuspendStatements.Length, _executed.Count - SuspendStatements.Length - ResumeStatements.Length).ToArray();
        }

        [Fact]
        public async Task ExecuteFileAsync_Statements_RunInOrderBetweenSuspendAndResume()
        {
            string[] statements = await RunAsync("INSERT INTO a VALUES (1);", "INSERT INTO b VALUES (2);");

            statements.Should().Equal("INSERT INTO a VALUES (1);", "INSERT INTO b VALUES (2);");
        }

        [Fact]
        public async Task ExecuteFileAsync_MultiLineStatement_IsJoinedUpToTheSemicolon()
        {
            string[] statements = await RunAsync("INSERT INTO a", "VALUES (1);  ");

            statements.Should().Equal($"INSERT INTO a{Environment.NewLine}VALUES (1);");
        }

        [Fact]
        public async Task ExecuteFileAsync_CommentsAndBlankLines_AreSkipped()
        {
            string[] statements = await RunAsync("-- a comment;", "", "   ", "DELETE FROM a;", "-- trailing comment");

            statements.Should().Equal("DELETE FROM a;");
        }

        [Fact]
        public async Task ExecuteFileAsync_LastStatementWithoutSemicolon_IsExecuted()
        {
            string[] statements = await RunAsync("DELETE FROM a;", "DELETE FROM b");

            statements.Should().Equal("DELETE FROM a;", "DELETE FROM b");
        }

        [Fact]
        public async Task ExecuteFileAsync_File_RunsInOneTransactionAndNothingOutsideIt()
        {
            await RunAsync("DELETE FROM a;");

            await _dao.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<ITransactionalAsyncDao, Task>>(), Arg.Any<IsolationLevel>(), Arg.Any<CancellationToken>());
            await _dao.DidNotReceiveWithAnyArgs().ExecuteNonQueryAsync(default(string)!);
        }

        [Fact]
        public async Task ExecuteFileAsync_FailingStatement_PropagatesItsException()
        {
            _transactionDao
                .ExecuteNonQueryAsync("BOOM;", Arg.Any<SqlParameter[]?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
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
}
