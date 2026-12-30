using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.Queries;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.Oracle;

public class OracleAsyncDao : BaseAsyncDao
{
    public const string ProviderName = "Oracle";

    public OracleAsyncDao(AsyncDaoOptions options, IAsyncDaoHelper asyncDaoHelper, IDbConnectionFactory connectionFactory)
        : base(options, asyncDaoHelper, connectionFactory)
    {
    }

    public override async Task<int> ExecuteBulkCopyAsync<T>(IEnumerable<T> items, string? tableName = null, int batchSize = 0, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
    {
        EntityDefinition<T> entityDefinition = new();

        Dictionary<string, List<object>> dataMap = [];

        string fieldNames =
            entityDefinition
                .PropertyInfoList
                .Select(x => DaoHelper.EscapeValue(x.ColumnName))
                .StringJoin(", ");

        foreach (T item in items)
        {
            foreach (EntityPropertyInfo entityPropertyInfo in entityDefinition.PropertyInfoList)
            {
                object value = entityDefinition.TypeAccessor[item, entityPropertyInfo.PropertyName];

                if (dataMap.TryGetValue(entityPropertyInfo.ColumnName, out List<object>? values))
                {
                    values.Add(value);
                }
                else
                {
                    dataMap.Add(entityPropertyInfo.ColumnName, [value]);
                }
            }
        }

        Dictionary<string, SqlParameter> parametersMap = new(dataMap.Count);
        foreach (var item in dataMap)
        {
            string paramName = DaoHelper.BuildParameterName(item.Key);
            Type type = item.Value.First().GetType();
            object value = item.Value.ToArray();

            SqlParameter param = new(type, paramName, value);
            parametersMap.Add(param.Name, param);
        }

        tableName ??= EntityHelper.GetEntityTableName(entityDefinition.Type);

        string query = $" INSERT /*+ APPEND */ INTO {Schema}{tableName} ({fieldNames}) VALUES ({parametersMap.Keys.StringJoin(", ")})";

        AsyncDaoCommand cmd = new(query, parametersMap.Values.ToArray());
        void commandFx(DbCommand cmd) => (cmd as OracleCommand)!.ArrayBindCount = items.Count();

        int affectedRecords = await ExecuteNonQueryCoreAsync(cmd, commandFx, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
        return affectedRecords;
    }

    public override async Task<int> ExecuteUpsertAsync<T>(IEnumerable<T> items, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
    {
        EntityDefinition<T> entityDefinition = new();
        EntityPropertyInfo[] columns = entityDefinition.PropertyInfoList;
        string[] pkFields = entityDefinition.PrimaryKeyFields;

        if (pkFields.Length == 0)
        {
            throw new NotSupportedException($"No primary key fields found in entity type {entityDefinition.Type.FullName}, unable to perform the upsert");
        }

        EntityPropertyInfo? untypedColumn = columns.FirstOrDefault(x => x.DbType == PropertyDbType.None);
        if (untypedColumn is not null)
        {
            throw new NotSupportedException($"The property {untypedColumn.PropertyName} of entity type {entityDefinition.Type.FullName} has no DbType, unable to perform the upsert");
        }

        T[] rows = items.ToArray();
        if (rows.Length == 0)
        {
            return 0;
        }

        object[][] columnValues =
            columns
                .Select(column => rows.Select(row => ToDbValue(column.DbType, entityDefinition.TypeAccessor[row, column.PropertyName])).ToArray())
                .ToArray();

        ThrowOnDuplicateKeys(columns, columnValues, rows.Length);

        SqlParameter[] parameters =
            columns
                .Select((column, i) => new SqlParameter(new OracleParameter
                {
                    ParameterName = DaoHelper.BuildParameterName(i),
                    OracleDbType = GetOracleDbType(column, columnValues[i]),
                    Value = columnValues[i]
                }))
                .ToArray();

        string upsertText = BuildUpsertText(columns, tableName ?? entityDefinition.TableName);

        AsyncDaoCommand cmd = new(upsertText, parameters);
        void commandFx(DbCommand cmd) => (cmd as OracleCommand)!.ArrayBindCount = rows.Length;

        int affectedRecords = await ExecuteNonQueryCoreAsync(cmd, commandFx, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
        return affectedRecords;
    }

    public override ITransactionalAsyncDao NewTransactionalAsyncDao(DbConnectionContext connectionContext) =>
        new OracleTransactionalAsyncDao(connectionContext, _options, DaoHelper, _connectionFactory);

    private string BuildUpsertText(EntityPropertyInfo[] columns, string tableName)
    {
        var mappedColumns =
            columns
                .Select((column, i) => (Name: DaoHelper.EscapeValue(column.ColumnName), Source: $"\"Col{i}\"", column.IsPrimaryKey, Parameter: DaoHelper.BuildParameterName(i)))
                .ToArray();

        string sourceFields = mappedColumns.Select(x => $"{x.Parameter} AS {x.Source}").StringJoin(", ");
        string joinCondition = mappedColumns.Where(x => x.IsPrimaryKey).Select(x => $"dst.{x.Name} = src.{x.Source}").StringJoin(" AND ");
        string updateFields = mappedColumns.Where(x => !x.IsPrimaryKey).Select(x => $"dst.{x.Name} = src.{x.Source}").StringJoin(", ");
        string insertFields = mappedColumns.Select(x => x.Name).StringJoin(", ");
        string insertValues = mappedColumns.Select(x => $"src.{x.Source}").StringJoin(", ");

        // An entity with only key columns has nothing to update
        string updateText = updateFields.Length == 0 ? string.Empty : $"WHEN MATCHED THEN UPDATE SET {updateFields}";

        return $@"
                MERGE INTO {Schema}{DaoHelper.EscapeValue(tableName)} dst
                USING (SELECT {sourceFields} FROM {DaoHelper.DummyTableName}) src
                ON ({joinCondition})
                {updateText}
                WHEN NOT MATCHED THEN
                    INSERT ({insertFields}) VALUES ({insertValues})";
    }

    private static object ToDbValue(PropertyDbType dbType, object? value)
    {
        object? dbValue = value is bool flag ? (flag ? 1 : 0) : value;

        return dbValue switch
        {
            null => DBNull.Value,
            _ when dbType is PropertyDbType.String or PropertyDbType.Clob => Convert.ToString(dbValue, CultureInfo.InvariantCulture)!,
            Enum => Convert.ChangeType(dbValue, Enum.GetUnderlyingType(dbValue.GetType()), CultureInfo.InvariantCulture),
            // A DATE holds no fractions of a second: dropped here too, so that the duplicate keys are compared as saved
            DateTime date when dbType == PropertyDbType.DateTime => date.AddTicks(-(date.Ticks % TimeSpan.TicksPerSecond)),
            _ => dbValue
        };
    }

    private static OracleDbType GetOracleDbType(EntityPropertyInfo column, object[] values) =>
        column.DbType switch
        {
            PropertyDbType.Boolean or PropertyDbType.Short => OracleDbType.Int16,
            PropertyDbType.Byte => OracleDbType.Byte,
            PropertyDbType.Integer => OracleDbType.Int32,
            PropertyDbType.Long => OracleDbType.Int64,
            PropertyDbType.Float => OracleDbType.Single,
            PropertyDbType.Double => OracleDbType.Double,
            PropertyDbType.Decimal or PropertyDbType.Numeric => OracleDbType.Decimal,
            PropertyDbType.DateTime => OracleDbType.Date,
            PropertyDbType.DateTime2 => OracleDbType.TimeStamp,
            PropertyDbType.Blob or PropertyDbType.ByteArray => OracleDbType.Blob,
            PropertyDbType.Clob => OracleDbType.NClob,
            // An NVARCHAR2 parameter keeps a VARCHAR2 key from using its index
            PropertyDbType.String when column.IsPrimaryKey && values.All(x => x is not string text || Ascii.IsValid(text)) => OracleDbType.Varchar2,
            PropertyDbType.String => OracleDbType.NVarchar2,
            _ => throw new NotSupportedException($"The DbType {column.DbType} of property {column.PropertyName} is not supported")
        };

    // The MERGE runs once per row: without this check the last of the duplicates would win silently
    private static void ThrowOnDuplicateKeys(EntityPropertyInfo[] columns, object[][] columnValues, int rowCount)
    {
        object[][] keyValues = columnValues.Where((_, i) => columns[i].IsPrimaryKey).ToArray();

        IEqualityComparer comparer = StructuralComparisons.StructuralEqualityComparer;
        HashSet<object[]> keys = new(EqualityComparer<object[]>.Create((x, y) => comparer.Equals(x, y), comparer.GetHashCode));

        for (int row = 0; row < rowCount; ++row)
        {
            if (!keys.Add(keyValues.Select(x => x[row]).ToArray()))
            {
                throw new ArgumentException($"The item at index {row} has the same primary key as a previous one", "items");
            }
        }
    }
}
