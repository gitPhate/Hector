using Hector.Data.Entities;
using Hector.Data.Queries;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

/// <summary>
/// Empties every test table before each test. The SQL written here quotes the identifiers with <c>"</c>, which
/// every provider accepts.
/// </summary>
public abstract class DatabaseTestsBase(DataDatabaseFixture fixture) : IAsyncLifetime
{
    private static readonly string[] _tables =
    [
        "\"Items\"", "\"NumberRows\"", "\"TextRows\"", "\"DateRows\"", "\"BinaryRows\"", "\"BooleanRows\"",
        "\"NoKeyRows\"", "\"KeyOnlyRows\"", "\"ShapedRows\"", "\"Order Details\"", "\"ReservedRows\"", "\"PreciseRows\"",
        $"\"{DataDatabaseFixture.CustomSchema}\".\"SchemaRows\""
    ];

    protected DataDatabaseFixture Fixture { get; } = fixture;

    protected IAsyncDao Dao => Fixture.Dao;

    public virtual async ValueTask InitializeAsync()
    {
        foreach (string table in _tables)
        {
            await ExecuteSqlAsync($"DELETE FROM {table}");
        }
    }

    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected async Task ExecuteSqlAsync(string sql)
    {
        await using DbConnection connection = await Fixture.OpenConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    protected async Task<int> CountAsync(string table)
    {
        await using DbConnection connection = await Fixture.OpenConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    /// <summary>Reads the rows of a table through a plain connection, ordered by the first column.</summary>
    protected async Task<T[]> ReadRowsAsync<T>(string table) where T : IBaseEntity, new()
    {
        EntityPropertyInfo[] columns =
            EntityHelper
                .GetEntityPropertyInfoList<T>()
                .OrderBy(x => x.ColumnOrder)
                .ToArray();

        await using DbConnection connection = await Fixture.OpenConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(", ", columns.Select(x => $"\"{x.ColumnName}\""))} FROM {table} ORDER BY 1";

        await using DbDataReader reader = await command.ExecuteReaderAsync();

        List<T> rows = [];
        while (await reader.ReadAsync())
        {
            T row = new();

            for (int i = 0; i < columns.Length; ++i)
            {
                if (!reader.IsDBNull(i))
                {
                    Type type = Nullable.GetUnderlyingType(columns[i].Type) ?? columns[i].Type;
                    object value = reader.GetValue(i);

                    columns[i].PropertyInfo.SetValue(row, value.GetType() == type ? value : Convert.ChangeType(value, type));
                }
            }

            rows.Add(row);
        }

        return rows.ToArray();
    }

    /// <summary>
    /// Runs the select inside a transaction: outside one every select fails, and these tests are not about that.
    /// </summary>
    protected async Task<T[]> SelectInTransactionAsync<T>(string query, params SqlParameter[] parameters)
    {
        T[] rows = [];
        await Dao.ExecuteInTransactionAsync(async dao => rows = await dao.ExecuteSelectQueryAsync<T>(query, parameters));

        return rows;
    }

    protected SqlParameter Parameter(Type type, string name, object? value) =>
        new(type, Dao.DaoHelper.BuildParameterName(name), value!);

    protected string ParameterName(string name) => Dao.DaoHelper.BuildParameterName(name);
}
