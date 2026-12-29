using FluentAssertions;
using Hector.Data.Tests.TestDoubles;
using Hector.Testing;
using NSubstitute;
using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.Tests;

public class BaseAsyncDaoTests
{
    private readonly InvalidOperationException _error = new("original");
    private readonly FakeDbTransaction _transaction = new() { RollbackError = new InvalidOperationException("rollback") };

    private TestAsyncDao NewDaoWithFailingCommandAndRollback()
    {
        DbCommand command = Substitute.For<DbCommand>();
        command.ExecuteNonQueryAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<int>(_error));

        return new(FakeConnectionFactory.Opening(new(command), _transaction));
    }

    private Task ExecuteFailingActionAsync(TestAsyncDao dao) =>
        dao.ExecuteInTransactionAsync(_ => Task.FromException(_error), cancellationToken: TestContext.Current.CancellationToken);

    // Bug #158
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteNonQueryAsync_ConnectionCannotBeOpened_PropagatesTheOriginalError()
    {
        TestAsyncDao dao = new(FakeConnectionFactory.Failing(_error));

        Func<Task> act = () => dao.ExecuteNonQueryAsync("q");

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(_error);
    }

    // Bug #158
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteInTransactionAsync_ConnectionCannotBeOpened_PropagatesTheOriginalError()
    {
        TestAsyncDao dao = new(FakeConnectionFactory.Failing(_error));

        Func<Task> act = () => dao.ExecuteInTransactionAsync(_ => Task.CompletedTask);

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(_error);
    }

    // Bug #157
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteNonQueryAsync_RollbackFailsToo_PropagatesTheOriginalError()
    {
        TestAsyncDao dao = NewDaoWithFailingCommandAndRollback();

        Func<Task> act = () => dao.ExecuteNonQueryAsync("q");

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(_error);
    }

    // Bug #157
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteInTransactionAsync_RollbackFailsToo_PropagatesTheOriginalError()
    {
        TestAsyncDao dao = new(FakeConnectionFactory.Opening(new(), _transaction));

        Func<Task> act = () => ExecuteFailingActionAsync(dao);

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(_error);
    }

    // Bug #156
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteNonQueryAsync_RollbackFailsToo_CommitsNothing()
    {
        TestAsyncDao dao = NewDaoWithFailingCommandAndRollback();

        Func<Task> act = () => dao.ExecuteNonQueryAsync("q");
        await act.Should().ThrowAsync<Exception>();

        _transaction.IsCommitted.Should().BeFalse();
    }

    // Bug #156
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteInTransactionAsync_RollbackFailsToo_CommitsNothing()
    {
        TestAsyncDao dao = new(FakeConnectionFactory.Opening(new(), _transaction));

        Func<Task> act = () => ExecuteFailingActionAsync(dao);
        await act.Should().ThrowAsync<Exception>();

        _transaction.IsCommitted.Should().BeFalse();
    }

    [Theory]
    [InlineData("dbo", "dbo.")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    public void Schema_FromOptions_ReturnsThePrefix(string schema, string expected)
    {
        TestAsyncDao dao = new(Substitute.For<IDbConnectionFactory>(), schema);

        dao.Schema.Should().Be(expected);
    }
}
