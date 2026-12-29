using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Tests.Shared;
using Hector.Testing;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Hector.Data.Oracle.Tests.IntegrationTests;

/// <summary>
/// The upsert cases of the shared suite on upper-case columns. The Oracle upsert does not escape the column names, so
/// on the shared entities every one of these fails for that alone, and would hide the other causes.
/// </summary>
[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class OracleUpperCaseUpsertIntegrationTests(OracleDataFixture fixture)
    : DatabaseTestsBase(fixture), IClassFixture<OracleDataFixture>
{
    private static readonly DateTime _date = new(2024, 2, 29, 13, 45, 59);

    private string CustomTable => $"\"{Fixture.CustomSchemaName}\".\"UPPER_SCHEMA_ROWS\"";

    public override async ValueTask InitializeAsync()
    {
        string[] tables =
        [
            "\"UPPER_ITEMS\"", "\"UPPER_NUMBERS\"", "\"UPPER_TEXTS\"", "\"UPPER_DATES\"", "\"UPPER_MOMENTS\"",
            "\"UPPER_BOOLEANS\"", "\"UPPER_SHAPED\"", "\"UPPER ORDER DETAILS\"", CustomTable
        ];

        foreach (string table in tables)
        {
            await ExecuteSqlAsync($"DELETE FROM {table}");
        }
    }

    private async Task AssertRoundTripAsync<T>(string table, params T[] items) where T : IBaseEntity, new()
    {
        int written = await Dao.ExecuteUpsertAsync(items);

        written.Should().Be(items.Length);
        (await ReadRowsAsync<T>(table)).Should().BeEquivalentTo(items, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task ExecuteUpsertAsync_ExistingAndNewRows_UpdatesAndInsertsThem()
    {
        await ExecuteSqlAsync("INSERT INTO \"UPPER_ITEMS\" (\"ID\", \"NAME\") VALUES (1, 'old'), (3, 'untouched')");

        await Dao.ExecuteUpsertAsync([new UpperItem { Id = 1, Name = "new" }, new UpperItem { Id = 2, Name = "two" }]);

        (await ReadRowsAsync<UpperItem>("\"UPPER_ITEMS\"")).Should().BeEquivalentTo
        (
            [new UpperItem { Id = 1, Name = "new" }, new UpperItem { Id = 2, Name = "two" }, new UpperItem { Id = 3, Name = "untouched" }]
        );
    }

    [Fact]
    public Task ExecuteUpsertAsync_FirstItemWithNullValues_SavesNull() =>
        AssertRoundTripAsync("\"UPPER_ITEMS\"", new UpperItem { Id = 1 }, new UpperItem { Id = 2, Name = "two" });

    [Fact]
    public Task ExecuteUpsertAsync_Integers_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"UPPER_NUMBERS\"",
            new UpperNumberRow { Id = 1, ByteValue = 255, ShortValue = -32000, IntegerValue = 2_000_000_000, LongValue = 9_000_000_000_000 },
            new UpperNumberRow { Id = 2 }
        );

    // Bug #186
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public Task ExecuteUpsertAsync_Fractions_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"UPPER_NUMBERS\"",
            new UpperNumberRow { Id = 1, FloatValue = 1.5f, DoubleValue = -1234567.25, DecimalValue = 1234567890.12345m, NumericValue = 12345678.1234m }
        );

    // Bug #186
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task ExecuteUpsertAsync_DecimalsUnderItalianCulture_RoundTrips()
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");

        try
        {
            await AssertRoundTripAsync("\"UPPER_NUMBERS\"", new UpperNumberRow { Id = 1, DecimalValue = 1234.5m, NumericValue = -0.5m });
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public Task ExecuteUpsertAsync_Text_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"UPPER_TEXTS\"",
            new UpperTextRow { Id = 1, StringValue = "àèìòù €", ClobValue = new string('x', 100_000) }
        );

    // Bug #188
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public Task ExecuteUpsertAsync_NullText_SavesNull() =>
        AssertRoundTripAsync("\"UPPER_TEXTS\"", new UpperTextRow { Id = 1 });

    // Bug #187
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public Task ExecuteUpsertAsync_TextWithXmlCharacters_RoundTrips() =>
        AssertRoundTripAsync("\"UPPER_TEXTS\"", new UpperTextRow { Id = 1, StringValue = "<a b=\"1\">& 'quoted'</a>" });

    [Fact]
    public Task ExecuteUpsertAsync_DateTimes_RoundTrips() =>
        AssertRoundTripAsync("\"UPPER_DATES\"", new UpperDateRow { Id = 1, DateTimeValue = _date }, new UpperDateRow { Id = 2 });

    // Bug #189
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public Task ExecuteUpsertAsync_DateTime2_RoundTrips() =>
        AssertRoundTripAsync("\"UPPER_MOMENTS\"", new UpperMomentRow { Id = 1, Moment = _date }, new UpperMomentRow { Id = 2 });

    // Bug #189
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public Task ExecuteUpsertAsync_DateTime2WithMilliseconds_KeepsThem() =>
        AssertRoundTripAsync("\"UPPER_MOMENTS\"", new UpperMomentRow { Id = 1, Moment = _date.AddMilliseconds(123) });

    [Fact]
    public Task ExecuteUpsertAsync_Booleans_RoundTrips() =>
        AssertRoundTripAsync
        (
            "\"UPPER_BOOLEANS\"",
            new UpperBooleanRow { Id = 1, Flag = true },
            new UpperBooleanRow { Id = 2, Flag = false },
            new UpperBooleanRow { Id = 3 }
        );

    [Fact]
    public Task ExecuteUpsertAsync_DeclarationOrderDifferingFromColumnOrder_MatchesColumnsByName() =>
        AssertRoundTripAsync("\"UPPER_SHAPED\"", new UpperShapedRow { Id = 1, Label = "one", Quantity = 10 });

    [Fact]
    public Task ExecuteUpsertAsync_TableNameNeedingEscaping_WritesTheRows() =>
        AssertRoundTripAsync("\"UPPER ORDER DETAILS\"", new UpperSpacedTableRow { Id = 1, Note = "n" });

    [Fact]
    public async Task ExecuteUpsertAsync_SchemaInTheOptions_WritesInThatSchema()
    {
        IAsyncDao dao = Fixture.NewDao(Fixture.CustomSchemaName);

        await dao.ExecuteUpsertAsync([new UpperSchemaRow { Id = 1, Name = "one" }]);

        (await CountAsync(CustomTable)).Should().Be(1);
    }

    [Fact]
    public async Task ExecuteUpsertAsync_InATransactionThatCompletes_CommitsTheRows()
    {
        await Dao.ExecuteInTransactionAsync(dao => dao.ExecuteUpsertAsync([new UpperItem { Id = 1, Name = "one" }]));

        (await CountAsync("\"UPPER_ITEMS\"")).Should().Be(1);
    }

    [Fact]
    public async Task ExecuteUpsertAsync_InATransactionThatFails_RollsTheRowsBack()
    {
        InvalidOperationException error = new("original");

        Func<Task> act = () => Dao.ExecuteInTransactionAsync(async dao =>
        {
            await dao.ExecuteUpsertAsync([new UpperItem { Id = 1, Name = "one" }]);
            throw error;
        });

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(error);
        (await CountAsync("\"UPPER_ITEMS\"")).Should().Be(0);
    }
}
