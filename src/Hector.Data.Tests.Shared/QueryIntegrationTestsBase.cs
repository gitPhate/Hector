using FluentAssertions;
using Hector.Testing;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

public abstract class QueryIntegrationTestsBase(DataDatabaseFixture fixture) : DatabaseTestsBase(fixture)
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await ExecuteSqlAsync("INSERT INTO \"Items\" (\"Id\", \"Name\") VALUES (1, 'one'), (2, NULL)");
    }

    // Bug #170
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_OutsideATransaction_ReturnsTheRows()
    {
        int[] ids = await Dao.ExecuteSelectQueryAsync<int>("SELECT \"Id\" FROM \"Items\" ORDER BY 1", cancellationToken: Xunit.TestContext.Current.CancellationToken);

        ids.Should().Equal(1, 2);
    }

    [Fact]
    public virtual async Task ExecuteSelectQueryAsync_EntityWithAParameter_ReturnsTheMatchingRows()
    {
        Item[] items = await SelectInTransactionAsync<Item>
        (
            $"SELECT \"Id\", \"Name\" FROM \"Items\" WHERE \"Id\" = {ParameterName("Id")}",
            Parameter(typeof(int), "Id", 1)
        );

        items.Should().BeEquivalentTo([new Item { Id = 1, Name = "one" }]);
    }

    // Bug #174
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_CancelledWhileReading_ThrowsOperationCanceledException()
    {
        using CancellationTokenSource source = new();

        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async dao =>
        {
            CancellingRow.CancelOnRead.Value = source;
            await dao.ExecuteSelectQueryAsync<CancellingRow>("SELECT \"Id\" FROM \"Items\"", cancellationToken: source.Token);
        });

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // Bug #175
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteScalarAsync_NoRowAsInt_ReturnsZero() =>
        (await Dao.ExecuteScalarAsync<int>("SELECT \"Id\" FROM \"Items\" WHERE \"Id\" = -1", cancellationToken: Xunit.TestContext.Current.CancellationToken))
            .Should().Be(0);

    [Fact]
    public virtual async Task ExecuteScalarAsync_NoRowAsString_ReturnsNull() =>
        (await Dao.ExecuteScalarAsync<string>("SELECT \"Name\" FROM \"Items\" WHERE \"Id\" = -1", cancellationToken: Xunit.TestContext.Current.CancellationToken))
            .Should().BeNull();

    // Bug #175
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteScalarAsync_NullAsNullableInt_ReturnsNull() =>
        (await Dao.ExecuteScalarAsync<int?>("SELECT CAST(NULL AS int)", cancellationToken: Xunit.TestContext.Current.CancellationToken))
            .Should().BeNull();

    // Bug #175
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteScalarAsync_NullAsString_ReturnsNull() =>
        (await Dao.ExecuteScalarAsync<string>("SELECT \"Name\" FROM \"Items\" WHERE \"Id\" = 2", cancellationToken: Xunit.TestContext.Current.CancellationToken))
            .Should().BeNull();

    // Bug #175
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteScalarAsync_AnotherNumericType_ConvertsIt() =>
        (await Dao.ExecuteScalarAsync<long>("SELECT CAST(7 AS int)", cancellationToken: Xunit.TestContext.Current.CancellationToken))
            .Should().Be(7);

    // Bug #146
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_NullAsNullableSingleValue_ReturnsNull() =>
        (await SelectInTransactionAsync<int?>("SELECT CAST(NULL AS int)")).Should().Equal([null]);

    // Bug #146
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_NullAsString_ReturnsNull() =>
        (await SelectInTransactionAsync<string>("SELECT \"Name\" FROM \"Items\" WHERE \"Id\" = 2")).Should().Equal([null]);

    [Fact]
    public virtual async Task ExecuteSelectQueryAsync_NullInANullableProperty_ReturnsNull()
    {
        Item[] items = await SelectInTransactionAsync<Item>("SELECT \"Id\", \"Name\" FROM \"Items\" WHERE \"Id\" = 2");

        items.Should().BeEquivalentTo([new Item { Id = 2 }]);
    }

    // Bug #147
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_NullAsInt_ThrowsNamingTheColumn()
    {
        Func<Task> act = () => SelectInTransactionAsync<int>("SELECT CAST(NULL AS int) AS \"Missing\"");

        await act.Should().ThrowAsync<Exception>().WithMessage("*Missing*");
    }

    // Bug #147
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_NullInAnIntProperty_ThrowsNamingTheColumn()
    {
        Func<Task> act = () => SelectInTransactionAsync<Item>("SELECT CAST(NULL AS int) AS \"Id\"");

        await act.Should().ThrowAsync<Exception>().WithMessage("*Id*");
    }

    // Bug #147
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_NullInAnIntTupleElement_ThrowsNamingTheColumn()
    {
        Func<Task> act = () => SelectInTransactionAsync<(int, int)>("SELECT 1, CAST(NULL AS int) AS \"Missing\"");

        await act.Should().ThrowAsync<Exception>().WithMessage("*Missing*");
    }

    // Bug #148
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteSelectQueryAsync_ColumnDifferingOnlyInCase_MapsIt()
    {
        Item[] items = await SelectInTransactionAsync<Item>("SELECT \"Id\" AS \"ID\", \"Name\" AS \"NAME\" FROM \"Items\" WHERE \"Id\" = 1");

        items.Should().BeEquivalentTo([new Item { Id = 1, Name = "one" }]);
    }

    [Fact]
    public virtual async Task ExecuteSelectQueryAsync_TwoColumnsDifferingOnlyInCase_MapsTheExactOne()
    {
        Item[] items = await SelectInTransactionAsync<Item>("SELECT 1 AS \"ID\", 2 AS \"Id\"");

        items.Should().BeEquivalentTo([new Item { Id = 2 }]);
    }

    [Fact]
    public virtual async Task ExecuteNonQueryAsync_NullParameter_SavesNull()
    {
        await Dao.ExecuteNonQueryAsync
        (
            $"INSERT INTO \"Items\" (\"Id\", \"Name\") VALUES (3, {ParameterName("Name")})",
            [Parameter(typeof(string), "Name", null)],
            cancellationToken: Xunit.TestContext.Current.CancellationToken
        );

        (await CountAsync("\"Items\" WHERE \"Id\" = 3 AND \"Name\" IS NULL")).Should().Be(1);
    }

    // Bug #154
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public virtual async Task ExecuteNonQueryAsync_ByteParameter_SavesIt()
    {
        await Dao.ExecuteNonQueryAsync
        (
            $"INSERT INTO \"NumberRows\" (\"Id\", \"ByteValue\") VALUES (1, {ParameterName("Byte")})",
            [Parameter(typeof(byte), "Byte", (byte)200)],
            cancellationToken: Xunit.TestContext.Current.CancellationToken
        );

        (await ReadRowsAsync<NumberRow>("\"NumberRows\"")).Should().BeEquivalentTo([new NumberRow { Id = 1, ByteValue = 200 }]);
    }

    [Fact]
    public virtual async Task ExecuteNonQueryAsync_DateTimeOfUnspecifiedKind_SavesItUnchanged()
    {
        DateTime value = new(2024, 2, 29, 13, 45, 59, DateTimeKind.Unspecified);

        await Dao.ExecuteNonQueryAsync
        (
            $"INSERT INTO \"DateRows\" (\"Id\", \"DateTimeValue\") VALUES (1, {ParameterName("Date")})",
            [Parameter(typeof(DateTime), "Date", value)],
            cancellationToken: Xunit.TestContext.Current.CancellationToken
        );

        (await ReadRowsAsync<DateRow>("\"DateRows\"")).Should().BeEquivalentTo([new DateRow { Id = 1, DateTimeValue = value }]);
    }

    [Fact]
    public virtual async Task ExecuteNonQueryAsync_ParametersInAnotherOrder_BindsThemByName()
    {
        await Dao.ExecuteNonQueryAsync
        (
            $"INSERT INTO \"KeyOnlyRows\" (\"Id\", \"Kind\") VALUES ({ParameterName("Id")}, {ParameterName("Kind")})",
            [Parameter(typeof(int), "Kind", 2), Parameter(typeof(int), "Id", 1)],
            cancellationToken: Xunit.TestContext.Current.CancellationToken
        );

        (await ReadRowsAsync<KeyOnlyRow>("\"KeyOnlyRows\"")).Should().BeEquivalentTo([new KeyOnlyRow { Id = 1, Kind = 2 }]);
    }

    [Fact]
    public virtual async Task ExecuteNonQueryAsync_ParameterUsedTwice_BindsBoth()
    {
        await Dao.ExecuteNonQueryAsync
        (
            $"INSERT INTO \"KeyOnlyRows\" (\"Id\", \"Kind\") VALUES ({ParameterName("Id")}, {ParameterName("Id")})",
            [Parameter(typeof(int), "Id", 1)],
            cancellationToken: Xunit.TestContext.Current.CancellationToken
        );

        (await ReadRowsAsync<KeyOnlyRow>("\"KeyOnlyRows\"")).Should().BeEquivalentTo([new KeyOnlyRow { Id = 1, Kind = 1 }]);
    }
}
