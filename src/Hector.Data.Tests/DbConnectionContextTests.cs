using FluentAssertions;
using Hector.Data.Tests.TestDoubles;
using Hector.Testing;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.Tests;

public class DbConnectionContextTests
{
    private readonly FakeDbConnection _connection = new();

    private async Task<DbConnectionContext> OpenInTransactionAsync(FakeDbTransaction transaction)
    {
        DbConnectionContext context = new(FakeConnectionFactory.Opening(_connection, transaction));
        await context.OpenInTransactionAsync(cancellationToken: TestContext.Current.CancellationToken);

        return context;
    }

    [Fact]
    public async Task CommitAsync_OpenTransaction_CommitsIt()
    {
        FakeDbTransaction transaction = new();
        using DbConnectionContext context = await OpenInTransactionAsync(transaction);

        await context.CommitAsync();

        transaction.IsCommitted.Should().BeTrue();
        context.TransactionStatus.Should().Be(TransactionStatus.Committed);
    }

    [Fact]
    public async Task CommitAsync_CommitFails_PropagatesTheError()
    {
        InvalidOperationException error = new("commit");
        using DbConnectionContext context = await OpenInTransactionAsync(new() { CommitError = error });

        Func<Task> act = async () => await context.CommitAsync();

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(error);
    }

    // Bug #155
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task CommitAsync_CommitFails_StatusIsNotCommitted()
    {
        using DbConnectionContext context = await OpenInTransactionAsync(new() { CommitError = new InvalidOperationException("commit") });

        Func<Task> act = async () => await context.CommitAsync();
        await act.Should().ThrowAsync<InvalidOperationException>();

        context.TransactionStatus.Should().NotBe(TransactionStatus.Committed);
    }

    [Fact]
    public async Task RollbackAsync_OpenTransaction_RollsItBack()
    {
        FakeDbTransaction transaction = new();
        using DbConnectionContext context = await OpenInTransactionAsync(transaction);

        await context.RollbackAsync();
        await context.CloseAsync();

        transaction.IsRolledBack.Should().BeTrue();
        transaction.IsCommitted.Should().BeFalse();
        context.TransactionStatus.Should().Be(TransactionStatus.RolledBack);
    }

    // Bug #156
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task CloseAsync_AfterAFailedRollback_CommitsNothing()
    {
        FakeDbTransaction transaction = new() { RollbackError = new InvalidOperationException("rollback") };
        using DbConnectionContext context = await OpenInTransactionAsync(transaction);
        Func<Task> rollback = async () => await context.RollbackAsync();
        await rollback.Should().ThrowAsync<InvalidOperationException>();

        await context.CloseAsync();

        transaction.IsCommitted.Should().BeFalse();
    }

    // Bug #156
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task CloseAsync_OpenTransaction_RollsItBack()
    {
        FakeDbTransaction transaction = new();
        using DbConnectionContext context = await OpenInTransactionAsync(transaction);

        await context.CloseAsync();

        transaction.IsCommitted.Should().BeFalse();
        transaction.IsRolledBack.Should().BeTrue();
        context.TransactionStatus.Should().Be(TransactionStatus.RolledBack);
    }

    [Fact]
    public async Task Dispose_OpenTransaction_RollsItBackAndClosesTheConnection()
    {
        FakeDbTransaction transaction = new();
        DbConnectionContext context = await OpenInTransactionAsync(transaction);

        context.Dispose();

        transaction.IsRolledBack.Should().BeTrue();
        transaction.IsCommitted.Should().BeFalse();
        _connection.IsClosed.Should().BeTrue();
    }

    [Fact]
    public async Task ChildContext_OfAnOpenContext_SharesConnectionAndTransaction()
    {
        FakeDbTransaction transaction = new();
        IDbConnectionFactory factory = FakeConnectionFactory.Opening(_connection, transaction);
        using DbConnectionContext parent = await OpenInTransactionAsync(transaction);
        using DbConnectionContext child = new(factory, parent);

        await child.OpenInTransactionAsync(cancellationToken: TestContext.Current.CancellationToken);

        child.DbConnection.Should().BeSameAs(_connection);
        child.DbTransaction.Should().BeSameAs(transaction);
        child.TransactionStatus.Should().Be(TransactionStatus.InProgress);
        child.NestingLevel.Should().Be(1);
    }

    [Fact]
    public async Task ChildContext_CommitRollbackCloseAndDispose_LeaveTheParentUntouched()
    {
        FakeDbTransaction transaction = new();
        using DbConnectionContext parent = await OpenInTransactionAsync(transaction);
        DbConnectionContext child = new(FakeConnectionFactory.Opening(new(), new()), parent);

        await child.CommitAsync();
        await child.RollbackAsync();
        await child.CloseAsync();
        child.Dispose();

        transaction.IsCommitted.Should().BeFalse();
        transaction.IsRolledBack.Should().BeFalse();
        _connection.IsClosed.Should().BeFalse();
        parent.TransactionStatus.Should().Be(TransactionStatus.InProgress);
    }

    [Fact]
    public void DbConnection_BeforeOpening_Throws()
    {
        using DbConnectionContext context = new(FakeConnectionFactory.Opening(_connection, null));

        Action act = () => _ = context.DbConnection;

        act.Should().Throw<Exception>().WithMessage("*open*");
    }
}
