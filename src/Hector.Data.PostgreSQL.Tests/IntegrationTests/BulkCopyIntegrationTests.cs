using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.Tests.Shared;
using Hector.Testing;
using Npgsql;
using System;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.PostgreSQL.Tests.IntegrationTests;

/// <summary>Cancels <see cref="CancelOnRead"/> while the row is being copied.</summary>
[EntityInfo(TableName = "Items")]
public class CancellingItem : IBaseEntity
{
    private string? _name;

    public CancellationTokenSource? CancelOnRead { get; set; }

    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Name", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Name
    {
        get
        {
            CancelOnRead?.Cancel();
            return _name;
        }
        set => _name = value;
    }
}

[EntityInfo(TableName = "DateMoments")]
public class MomentItem : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Moment", DbType = PropertyDbType.DateTime, ColumnOrder = 20)]
    public DateTime Moment { get; set; }
}

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class BulkCopyIntegrationTests(PostgreSQLDataFixture fixture) : IClassFixture<PostgreSQLDataFixture>, IAsyncLifetime
{
    private IAsyncDao Dao => fixture.Dao;

    public async ValueTask InitializeAsync() => await ExecuteScalarAsync("DELETE FROM \"Items\"");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<object?> ExecuteScalarAsync(string sql)
    {
        await using DbConnection connection = await fixture.OpenConnectionAsync();
        await using NpgsqlCommand command = new(sql, (NpgsqlConnection)connection);
        return await command.ExecuteScalarAsync();
    }

    private async Task<long> CountItemsAsync() => (long)(await ExecuteScalarAsync("SELECT COUNT(*) FROM \"Items\""))!;

    [Theory]
    [InlineData("RealItems")]
    [InlineData("BigintItems")]
    public async Task ExecuteBulkCopyAsync_ColumnOfAnotherNumericType_StoresTheValue(string tableName)
    {
        await ExecuteScalarAsync($"DELETE FROM \"{tableName}\"");

        int written = await Dao.ExecuteBulkCopyAsync([new Item { Id = 7 }], tableName);

        written.Should().Be(1);
        (await ExecuteScalarAsync($"SELECT \"Id\"::text FROM \"{tableName}\"")).Should().Be("7");
    }

    // UNNEST cannot write these columns, so they show that COPY is still used
    [Theory]
    [InlineData("JsonItems", "{\"a\":1}")]
    [InlineData("EnumItems", "happy")]
    public async Task ExecuteBulkCopyAsync_StringIntoATextLikeColumn_StoresTheValue(string tableName, string value)
    {
        await ExecuteScalarAsync($"DELETE FROM \"{tableName}\"");

        await Dao.ExecuteBulkCopyAsync([new Item { Id = 1, Name = value }], tableName);

        (await ExecuteScalarAsync($"SELECT \"Name\"::text FROM \"{tableName}\"")).Should().Be(value);
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_NullProperty_StoresNull()
    {
        await Dao.ExecuteBulkCopyAsync([new Item { Id = 1 }]);

        (await ExecuteScalarAsync("SELECT \"Name\" IS NULL FROM \"Items\"")).Should().Be(true);
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_DateTimeIntoADateColumn_StoresTheDate()
    {
        await ExecuteScalarAsync("DELETE FROM \"DateMoments\"");

        await Dao.ExecuteBulkCopyAsync([new MomentItem { Id = 1, Moment = new DateTime(2024, 6, 1, 12, 0, 0) }], "DateMoments");

        (await ExecuteScalarAsync("SELECT \"Moment\"::text FROM \"DateMoments\"")).Should().Be("2024-06-01");
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_DateTimeIntoATimestamptzColumn_UsesTheSessionTimeZone()
    {
        await ExecuteScalarAsync("DELETE FROM \"ZonedMoments\"");
        IAsyncDao dao = fixture.NewDao(string.Empty, connectionString: $"{fixture.Context.ConnectionString};Timezone=Europe/Rome");

        await dao.ExecuteBulkCopyAsync([new MomentItem { Id = 1, Moment = new DateTime(2024, 6, 1, 12, 0, 0) }], "ZonedMoments");

        (await ExecuteScalarAsync("SELECT \"Moment\" = TIMESTAMPTZ '2024-06-01 12:00+02' FROM \"ZonedMoments\"")).Should().Be(true);
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_MismatchedTableInACustomSchema_StoresTheValue()
    {
        await ExecuteScalarAsync("DELETE FROM custom.\"RealItems\"");

        await fixture.NewDao(fixture.CustomSchemaName).ExecuteBulkCopyAsync([new Item { Id = 7 }], "RealItems");

        (await ExecuteScalarAsync("SELECT \"Id\"::text FROM custom.\"RealItems\"")).Should().Be("7");
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_TableLockedByAnotherSession_FailsWithinTheTimeout()
    {
        await using (DbConnection blocker = await fixture.OpenConnectionAsync())
        {
            await using DbTransaction transaction = await blocker.BeginTransactionAsync();
            await using NpgsqlCommand command = new("LOCK TABLE \"Items\" IN ACCESS EXCLUSIVE MODE", (NpgsqlConnection)blocker, (NpgsqlTransaction)transaction);
            await command.ExecuteNonQueryAsync();

            Stopwatch watch = Stopwatch.StartNew();
            Func<Task> action = () => Dao.ExecuteBulkCopyAsync([new Item { Id = 1 }], timeoutInSeconds: 1);

            await action.Should().ThrowAsync<NpgsqlException>().WithInnerException<NpgsqlException, TimeoutException>();
            watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
        }

        (await CountItemsAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_CancelledWhileCopying_WritesNothing()
    {
        using CancellationTokenSource source = new();
        CancellingItem[] items = Enumerable.Range(1, 1000).Select(x => new CancellingItem { Id = x }).ToArray();
        items[500].CancelOnRead = source;

        Func<Task> action = () => Dao.ExecuteBulkCopyAsync(items, cancellationToken: source.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
        (await CountItemsAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ExecuteBulkCopyAsync_ServerRejectsALaterRow_WritesNothing()
    {
        Item[] items = Enumerable.Range(1, 1000).Select(x => new Item { Id = x }).ToArray();
        items[500].Id = 1;

        Func<Task> action = () => Dao.ExecuteBulkCopyAsync(items);

        (await action.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
        (await CountItemsAsync()).Should().Be(0);
    }
}
