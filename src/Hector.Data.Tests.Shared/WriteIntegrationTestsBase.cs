using FluentAssertions;
using Hector.Data.Entities;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

/// <summary>What bulk copy and upsert have in common: every test here runs for both.</summary>
public abstract class WriteIntegrationTestsBase(DataDatabaseFixture fixture) : DatabaseTestsBase(fixture)
{
    private static readonly DateTime _date = new(2024, 2, 29, 13, 45, 59);

    protected abstract Task<int> WriteAsync<T>(IAsyncDao dao, T[] items, string? tableName = null) where T : IBaseEntity;

    private async Task AssertRoundTripAsync<T>(string table, params T[] items) where T : IBaseEntity, new()
    {
        int written = await WriteAsync(Dao, items);

        written.Should().Be(items.Length);
        (await ReadRowsAsync<T>(table)).Should().BeEquivalentTo
        (
            items,
            options => options
                .WithStrictOrdering()
                .Using<byte[]>(x => x.Subject.Should().Equal(x.Expectation))
                .WhenTypeIs<byte[]>()
        );
    }

    [Fact]
    public virtual Task Write_Numbers_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"NumberRows\"",
            new NumberRow
            {
                Id = 1,
                ByteValue = 255,
                ShortValue = -32000,
                IntegerValue = 2_000_000_000,
                LongValue = 9_000_000_000_000,
                FloatValue = 1.5f,
                DoubleValue = -1234567.25,
                DecimalValue = 1234567890.12345m,
                NumericValue = 12345678.1234m
            },
            new NumberRow { Id = 2 }
        );

    [Fact]
    public virtual Task Write_Text_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"TextRows\"",
            new TextRow { Id = 1, StringValue = "<a b=\"1\">& 'quoted' àèìòù €</a>", ClobValue = new string('x', 100_000) },
            new TextRow { Id = 2 }
        );

    [Fact]
    public virtual Task Write_DateTimes_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"DateRows\"",
            new DateRow { Id = 1, DateTimeValue = _date, DateTime2Value = _date },
            new DateRow { Id = 2 }
        );

    [Fact]
    public virtual Task Write_DateTime2WithMilliseconds_KeepsThem() =>
        AssertRoundTripAsync("\"PreciseRows\"", new PreciseRow { Id = 1, Moment = _date.AddMilliseconds(123) });

    [Fact]
    public virtual Task Write_Binary_RoundTrips()
    {
        byte[] large = Enumerable.Range(0, 100 * 1024).Select(x => (byte)x).ToArray();

        return AssertRoundTripAsync
        (
            "\"BinaryRows\"",
            new BinaryRow { Id = 1, ByteArrayValue = [0, 1, 255], BlobValue = large },
            new BinaryRow { Id = 2 }
        );
    }

    [Fact]
    public virtual Task Write_Booleans_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"BooleanRows\"",
            new BooleanRow { Id = 1, Flag = true },
            new BooleanRow { Id = 2, Flag = false },
            new BooleanRow { Id = 3 }
        );

    [Fact]
    public virtual async Task Write_DecimalsUnderItalianCulture_RoundTrips()
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");

        try
        {
            await AssertRoundTripAsync("\"PreciseRows\"", new PreciseRow { Id = 1, Moment = _date, DecimalValue = 1234.5m, NumericValue = -0.5m });
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public virtual Task Write_FirstItemWithNullValues_SavesNull() =>
        AssertRoundTripAsync("\"Items\"", new Item { Id = 1 }, new Item { Id = 2, Name = "two" });

    // The missing table tells whether a statement ran
    [Fact]
    public virtual async Task Write_EmptyList_ReturnsZeroAndRunsNothing() =>
        (await WriteAsync(Dao, Array.Empty<Item>(), "MissingTable")).Should().Be(0);

    [Fact]
    public virtual Task Write_DeclarationOrderDifferingFromColumnOrder_MatchesColumnsByName() =>
        AssertRoundTripAsync("\"ShapedRows\"", new ShapedRow { Id = 1, Label = "one", Quantity = 10 });

    [Fact]
    public virtual async Task Write_TableNameNeedingEscaping_WritesTheRows() =>
        await AssertRoundTripAsync("\"Order Details\"", new SpacedTableRow { Id = 1, Note = "n" });

    [Fact]
    public virtual async Task Write_ColumnNamesNeedingEscaping_WritesTheRows() =>
        await AssertRoundTripAsync("\"ReservedRows\"", new ReservedColumnRow { Order = 1, UnitPrice = 5 });

    [Fact]
    public virtual async Task Write_SchemaInTheOptions_WritesInThatSchema()
    {
        IAsyncDao dao = Fixture.NewDao(Fixture.CustomSchemaName);

        await WriteAsync(dao, [new SchemaRow { Id = 1, Name = "one" }]);

        (await CountAsync($"\"{Fixture.CustomSchemaName}\".\"SchemaRows\"")).Should().Be(1);
    }

    [Fact]
    public virtual async Task Write_InATransactionThatCompletes_CommitsTheRows()
    {
        await Dao.ExecuteInTransactionAsync(dao => WriteAsync(dao, [new Item { Id = 1, Name = "one" }]));

        (await CountAsync("\"Items\"")).Should().Be(1);
    }

    [Fact]
    public virtual async Task Write_InATransactionThatFails_RollsTheRowsBack()
    {
        InvalidOperationException error = new("original");

        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async dao =>
        {
            await WriteAsync(dao, [new Item { Id = 1, Name = "one" }]);
            throw error;
        });

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(error);
        (await CountAsync("\"Items\"")).Should().Be(0);
    }
}
