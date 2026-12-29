using FluentAssertions;
using Hector.Testing;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Data.Common;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

public abstract class TransactionIntegrationTestsBase(DataDatabaseFixture fixture) : DatabaseTestsBase(fixture)
{
    private const string Insert = "INSERT INTO \"Items\" (\"Id\") VALUES (1)";

    private readonly InvalidOperationException _error = new("original");

    private DbConnectionContext NewContext() => new(Fixture.ServiceProvider.GetRequiredService<IDbConnectionFactory>());

    private static async Task ExecuteAsync(DbConnectionContext context, string sql)
    {
        await using DbCommand command = context.NewDbCommand(context.DbConnection, new AsyncDaoCommand(sql, null), 30);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Kills the server session of the DAO's transaction, so that nothing more can run on it.</summary>
    private async Task KillSessionAsync(ITransactionalAsyncDao dao)
    {
        int sessionId = await dao.ExecuteScalarAsync<int>(Fixture.SessionIdQuery);
        await ExecuteSqlAsync(Fixture.KillSessionStatement(sessionId));
    }

    private IAsyncDao NewUnreachableDao()
    {
        DbConnectionStringBuilder builder = new() { ConnectionString = Fixture.Context.ConnectionString };
        builder["Database"] = "missing_database";

        return Fixture.NewDao(string.Empty, connectionString: builder.ConnectionString);
    }

    [Fact]
    public virtual async Task ExecuteInTransactionAsync_ActionCompletes_CommitsTheRows()
    {
        await Dao.ExecuteInTransactionAsync(dao => dao.ExecuteNonQueryAsync(Insert));

        (await CountAsync("\"Items\"")).Should().Be(1);
    }

    [Fact]
    public virtual async Task ExecuteInTransactionAsync_ActionThrows_RollsBackAndPropagatesTheError()
    {
        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async dao =>
        {
            await dao.ExecuteNonQueryAsync(Insert);
            throw _error;
        });

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(_error);
        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    [Fact]
    public virtual async Task ExecuteNonQueryAsync_Completes_CommitsTheRows()
    {
        await Dao.ExecuteNonQueryAsync(Insert, cancellationToken: Xunit.TestContext.Current.CancellationToken);

        (await CountAsync("\"Items\"")).Should().Be(1);
    }

    [Fact]
    public virtual async Task ExecuteNonQueryAsync_SecondStatementFails_SavesNeither()
    {
        Func<Task> act = () => Dao.ExecuteNonQueryAsync($"{Insert}; {Insert};", cancellationToken: Xunit.TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<DbException>();
        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    [Fact]
    public virtual async Task ExecuteInTransactionAsync_NestedBlock_JoinsTheOuterTransaction()
    {
        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async outer =>
        {
            await outer.ExecuteInTransactionAsync(inner => inner.ExecuteNonQueryAsync(Insert));
            throw _error;
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    [Fact]
    public virtual async Task ExecuteInTransactionAsync_NestedBlockCompletes_CommitsWithTheOuterOne()
    {
        await Dao.ExecuteInTransactionAsync(outer => outer.ExecuteInTransactionAsync(inner => inner.ExecuteNonQueryAsync(Insert)));

        (await CountAsync("\"Items\"")).Should().Be(1);
    }

    // Bug #158
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteNonQueryAsync_ConnectionCannotBeOpened_PropagatesTheOriginalError()
    {
        IAsyncDao dao = NewUnreachableDao();

        Func<Task> act = () => dao.ExecuteNonQueryAsync(Insert);

        await act.Should().ThrowAsync<DbException>();
    }

    // Bug #158
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteInTransactionAsync_ConnectionCannotBeOpened_PropagatesTheOriginalError()
    {
        IAsyncDao dao = NewUnreachableDao();

        Func<Task> act = () => dao.ExecuteInTransactionAsync(_ => Task.CompletedTask);

        await act.Should().ThrowAsync<DbException>();
    }

    // Bug #157
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteInTransactionAsync_RollbackFailsToo_PropagatesTheOriginalError()
    {
        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async dao =>
        {
            await dao.ExecuteNonQueryAsync(Insert);
            await KillSessionAsync(dao);
            throw _error;
        });

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(_error);
        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    [Fact]
    public virtual async Task ExecuteInTransactionAsync_CommitFails_PropagatesTheError()
    {
        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async dao =>
        {
            await dao.ExecuteNonQueryAsync(Insert);
            await KillSessionAsync(dao);
        });

        await act.Should().ThrowAsync<Exception>();
        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    // Bug #155
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task CommitAsync_CommitFails_StatusIsNotCommitted()
    {
        using DbConnectionContext context = NewContext();
        await context.OpenInTransactionAsync(cancellationToken: Xunit.TestContext.Current.CancellationToken);

        await using DbCommand command = context.NewDbCommand(context.DbConnection, new AsyncDaoCommand(Fixture.SessionIdQuery, null), 30);
        int sessionId = Convert.ToInt32(await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
        await ExecuteSqlAsync(Fixture.KillSessionStatement(sessionId));

        Func<Task> act = async () => await context.CommitAsync();

        await act.Should().ThrowAsync<Exception>();
        context.TransactionStatus.Should().NotBe(TransactionStatus.Committed);
    }

    [Fact]
    public virtual async Task CommitAsync_OpenTransaction_CommitsTheRows()
    {
        using DbConnectionContext context = NewContext();
        await context.OpenInTransactionAsync(cancellationToken: Xunit.TestContext.Current.CancellationToken);
        await ExecuteAsync(context, Insert);

        await context.CommitAsync();
        await context.CloseAsync();

        (await CountAsync("\"Items\"")).Should().Be(1);
    }

    [Fact]
    public virtual async Task RollbackAsync_OpenTransaction_DiscardsTheRows()
    {
        using DbConnectionContext context = NewContext();
        await context.OpenInTransactionAsync(cancellationToken: Xunit.TestContext.Current.CancellationToken);
        await ExecuteAsync(context, Insert);

        await context.RollbackAsync();
        await context.CloseAsync();

        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    [Fact]
    public virtual async Task Dispose_OpenTransaction_RollsItBack()
    {
        using (DbConnectionContext context = NewContext())
        {
            await context.OpenInTransactionAsync(cancellationToken: Xunit.TestContext.Current.CancellationToken);
            await ExecuteAsync(context, Insert);
        }

        (await CountAsync("\"Items\"")).Should().Be(0);
    }

    // Bug #156
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task CloseAsync_OpenTransaction_RollsItBack()
    {
        using DbConnectionContext context = NewContext();
        await context.OpenInTransactionAsync(cancellationToken: Xunit.TestContext.Current.CancellationToken);
        await ExecuteAsync(context, Insert);

        await context.CloseAsync();

        (await CountAsync("\"Items\"")).Should().Be(0);
    }
}
