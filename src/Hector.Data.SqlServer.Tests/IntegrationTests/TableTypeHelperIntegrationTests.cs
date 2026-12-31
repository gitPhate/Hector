using FluentAssertions;
using Hector.Testing;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;

namespace Hector.Data.SqlServer.Tests.IntegrationTests;

[Trait(TestTraits.Category, TestTraits.Categories.Integration)]
public class TableTypeHelperIntegrationTests(SqlServerDataFixture fixture) : IClassFixture<SqlServerDataFixture>, IAsyncLifetime
{
    // The types written by hand for the upsert would be compared too: every test starts with none
    public async ValueTask InitializeAsync()
    {
        foreach (string[] type in await QueryAsync("SELECT SCHEMA_NAME(schema_id), name FROM sys.table_types"))
        {
            await ExecuteSqlAsync($"DROP TYPE [{type[0]}].[{type[1]}]");
        }

        await ExecuteSqlAsync("DROP TABLE IF EXISTS dbo.[Plain]");
        await ExecuteSqlAsync("DROP TABLE IF EXISTS dbo.[Unordered]");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task ExecuteSqlAsync(string sql)
    {
        await using DbConnection connection = await fixture.OpenConnectionAsync();
        await using SqlCommand command = new(sql, (SqlConnection)connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string[][]> QueryAsync(string sql)
    {
        await using DbConnection connection = await fixture.OpenConnectionAsync();
        await using SqlCommand command = new(sql, (SqlConnection)connection);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();

        List<string[]> rows = [];
        while (await reader.ReadAsync())
        {
            string[] row = new string[reader.FieldCount];
            for (int i = 0; i < row.Length; ++i)
            {
                row[i] = Convert.ToString(reader.GetValue(i))!;
            }

            rows.Add(row);
        }

        return rows.ToArray();
    }

    /// <summary>Schema, type, column, SQL type and length in bytes of every table type.</summary>
    private Task<string[][]> ReadTableTypesAsync() =>
        QueryAsync
        (
            """
            SELECT SCHEMA_NAME(t.schema_id), t.name, c.name, st.name, c.max_length
            FROM sys.table_types t
            INNER JOIN sys.columns c ON t.type_table_object_id = c.object_id
            INNER JOIN sys.types st ON c.user_type_id = st.user_type_id
            ORDER BY t.name, c.column_id
            """
        );

    // The transactional DAO keeps the select bug from hiding what the test is about
    private static Task CreateTypesAsync(IAsyncDao dao, params Type[] types) =>
        dao.ExecuteInTransactionAsync(x => CreateFromAssemblyAsync(x, types));

    private static Task CreateFromAssemblyAsync(IAsyncDao dao, params Type[] types) =>
        new TableTypeHelper(dao)
            .CreateTableTypesForEntitiesAsync(typeof(PlainRow).Assembly, (type, _) => Array.IndexOf(types, type) >= 0);

    private async Task AssertSecondRunDoesNothingAsync(Type type)
    {
        await CreateTypesAsync(fixture.Dao, type);
        string[][] created = await ReadTableTypesAsync();
        string[][] createdIds = await ReadTableTypeIdsAsync();

        Func<Task> act = () => CreateTypesAsync(fixture.Dao, type);

        await act.Should().NotThrowAsync();
        (await ReadTableTypesAsync()).Should().BeEquivalentTo(created);
        (await ReadTableTypeIdsAsync()).Should().BeEquivalentTo(createdIds);
    }

    // A recreated type gets a new id, even when its columns are the same
    private Task<string[][]> ReadTableTypeIdsAsync() =>
        QueryAsync("SELECT name, type_table_object_id FROM sys.table_types");

    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_PlainDao_CreatesTheTypes()
    {
        await CreateFromAssemblyAsync(fixture.Dao, typeof(PlainRow));

        (await ReadTableTypesAsync()).Should().BeEquivalentTo
        (
            new string[][] { ["dbo", "T_Plain", "Id", "int", "4"], ["dbo", "T_Plain", "Name", "nvarchar", "40"] },
            options => options.WithStrictOrdering()
        );
    }

    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_TypeListWithAChangedEntity_RecreatesTheType()
    {
        await ExecuteSqlAsync("CREATE TYPE dbo.[T_Plain] AS TABLE ([Id] int NOT NULL, [Name] nvarchar(10) NULL)");

        await new TableTypeHelper(fixture.Dao).CreateTableTypesForEntitiesAsync([typeof(PlainRow)]);

        (await ReadTableTypesAsync()).Should().BeEquivalentTo
        (
            new string[][] { ["dbo", "T_Plain", "Id", "int", "4"], ["dbo", "T_Plain", "Name", "nvarchar", "40"] },
            options => options.WithStrictOrdering()
        );
    }

    [Fact]
    public Task CreateTableTypesForEntitiesAsync_RunTwice_DoesNothingTheSecondTime() =>
        AssertSecondRunDoesNothingAsync(typeof(PlainRow));

    [Fact]
    public Task CreateTableTypesForEntitiesAsync_RunTwiceWithBinaryColumn_DoesNothingTheSecondTime() =>
        AssertSecondRunDoesNothingAsync(typeof(BinaryColumnRow));

    [Fact]
    public Task CreateTableTypesForEntitiesAsync_RunTwiceWithByteColumn_DoesNothingTheSecondTime() =>
        AssertSecondRunDoesNothingAsync(typeof(ByteColumnRow));

    [Fact]
    public Task CreateTableTypesForEntitiesAsync_RunTwiceWithNumericColumn_DoesNothingTheSecondTime() =>
        AssertSecondRunDoesNothingAsync(typeof(NumericColumnRow));

    [Fact]
    public Task CreateTableTypesForEntitiesAsync_RunTwiceWithEveryColumnType_DoesNothingTheSecondTime() =>
        AssertSecondRunDoesNothingAsync(typeof(AllTypesRow));

    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_ColumnRemoved_RecreatesTheType()
    {
        await ExecuteSqlAsync("CREATE TYPE dbo.[T_Plain] AS TABLE ([Id] int NOT NULL, [Name] nvarchar(20) NULL, [Removed] int NULL)");

        await CreateTypesAsync(fixture.Dao, typeof(PlainRow));

        (await ReadTableTypesAsync()).Select(x => x[2]).Should().Equal("Id", "Name");
    }

    // The alias type takes the name of the type of ByteColumnRow, so that its creation fails after the drop
    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_CreationFails_KeepsTheExistingTypes()
    {
        await ExecuteSqlAsync("CREATE TYPE dbo.[T_Plain] AS TABLE ([Id] int NOT NULL, [Name] nvarchar(10) NULL)");
        await ExecuteSqlAsync("CREATE TYPE dbo.[T_Bytes] FROM int");

        try
        {
            string[][] existing = await ReadTableTypesAsync();

            Func<Task> act = () => CreateTypesAsync(fixture.Dao, typeof(PlainRow), typeof(ByteColumnRow));

            await act.Should().ThrowAsync<SqlException>();
            (await ReadTableTypesAsync()).Should().BeEquivalentTo(existing);
        }
        finally
        {
            await ExecuteSqlAsync("DROP TYPE dbo.[T_Bytes]");
        }
    }

    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_EntityChanged_RecreatesTheType()
    {
        await ExecuteSqlAsync("CREATE TYPE dbo.[T_Plain] AS TABLE ([Id] int NOT NULL, [Name] nvarchar(10) NULL)");

        await CreateTypesAsync(fixture.Dao, typeof(PlainRow));

        (await ReadTableTypesAsync()).Should().BeEquivalentTo
        (
            new string[][] { ["dbo", "T_Plain", "Id", "int", "4"], ["dbo", "T_Plain", "Name", "nvarchar", "40"] },
            options => options.WithStrictOrdering()
        );
    }

    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_SchemaInTheOptions_CreatesTheTypeThere()
    {
        await CreateTypesAsync(fixture.NewDao(SqlServerDataFixture.CustomSchema), typeof(PlainRow));

        (await ReadTableTypesAsync()).Should().OnlyContain(x => x[0] == SqlServerDataFixture.CustomSchema);
    }

    [Fact]
    public async Task CreateTableTypesForEntitiesAsync_SameTypeInAnotherSchema_CreatesTheTypeInTheSchemaOfTheOptions()
    {
        await CreateTypesAsync(fixture.Dao, typeof(PlainRow));

        await CreateTypesAsync(fixture.NewDao(SqlServerDataFixture.CustomSchema), typeof(PlainRow));

        (await ReadTableTypesAsync()).Select(x => x[0]).Distinct().Should().BeEquivalentTo(["dbo", SqlServerDataFixture.CustomSchema]);
    }

    // Bug #161
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public async Task CreateTableTypesForEntitiesAsync_StringWithoutMaxLength_CreatesNvarcharMax()
    {
        await CreateTypesAsync(fixture.Dao, typeof(UnboundedRow));

        (await ReadTableTypesAsync()).Should().BeEquivalentTo(new string[][] { ["dbo", "T_Unbounded", "Text", "nvarchar", "-1"] }, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task ExecuteUpsertAsync_TypeCreatedByTheHelper_WritesTheRows()
    {
        await ExecuteSqlAsync("CREATE TABLE dbo.[Plain] ([Id] int NOT NULL PRIMARY KEY, [Name] nvarchar(20) NULL)");
        await CreateTypesAsync(fixture.Dao, typeof(PlainRow));

        await fixture.Dao.ExecuteUpsertAsync([new PlainRow { Id = 1, Name = "one" }]);

        (await QueryAsync("SELECT [Id], [Name] FROM dbo.[Plain]")).Should().BeEquivalentTo(new string[][] { ["1", "one"] }, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task ExecuteUpsertAsync_TypeOfAnUnorderedEntityCreatedByTheHelper_WritesTheRightColumns()
    {
        await ExecuteSqlAsync("CREATE TABLE dbo.[Unordered] ([Id] int NOT NULL PRIMARY KEY, [Name] nvarchar(20) NULL)");
        await CreateTypesAsync(fixture.Dao, typeof(UnorderedRow));

        await fixture.Dao.ExecuteUpsertAsync([new UnorderedRow { Id = 1, Name = "2" }]);

        (await QueryAsync("SELECT [Id], [Name] FROM dbo.[Unordered]")).Should().BeEquivalentTo(new string[][] { ["1", "2"] }, options => options.WithStrictOrdering());
    }
}
