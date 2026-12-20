using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.Queries;
using Npgsql;
using NpgsqlTypes;
using System;
using System.Linq;

namespace Hector.Data.PostgreSQL
{
    /// <summary>
    /// Builds the statements and the parameters used by the PostgreSQL bulk copy and upsert: every column is sent as
    /// a typed array parameter and expanded to rows with <c>UNNEST</c>.
    /// </summary>
    public static class PostgreSQLInsertBuilder
    {
        public static EntityPropertyInfo[] GetOrderedColumns(EntityDefinition entityDefinition) =>
            entityDefinition
                .PropertyInfoList
                .OrderBy(x => x.ColumnOrder)
                .ToArray();

        public static string BuildInsertText(IAsyncDaoHelper daoHelper, string schema, string tableName, EntityPropertyInfo[] columns)
        {
            var escapedColumns = columns.Select(x => daoHelper.EscapeValue(x.ColumnName));
            string columnList = escapedColumns.StringJoin(", ");
            string parameterList = columns.Select((_, i) => daoHelper.BuildParameterName(i)).StringJoin(", ");

            return
                $"INSERT INTO {schema}{daoHelper.EscapeValue(tableName)} ({columnList}) "
                + $"SELECT {columnList} FROM UNNEST({parameterList}) AS S({columnList})";
        }

        public static string BuildUpsertText(IAsyncDaoHelper daoHelper, string schema, string tableName, EntityPropertyInfo[] columns, string[] primaryKeyFields)
        {
            if (primaryKeyFields.Length == 0)
            {
                throw new NotSupportedException($"No primary key fields found for the table {tableName}, unable to perform the upsert");
            }

            string insertText = BuildInsertText(daoHelper, schema, tableName, columns);
            string conflictFields = primaryKeyFields.Select(daoHelper.EscapeValue).StringJoin(", ");

            string[] updateFields =
                columns
                    .Select(x => x.ColumnName)
                    .Except(primaryKeyFields)
                    .ToArray();

            string conflictAction =
                updateFields.Length == 0
                    ? "DO NOTHING"
                    : "DO UPDATE SET " + updateFields.Select(x => $"{daoHelper.EscapeValue(x)} = EXCLUDED.{daoHelper.EscapeValue(x)}").StringJoin(", ");

            return $"{insertText} ON CONFLICT ({conflictFields}) {conflictAction}";
        }

        public static SqlParameter[] BuildParameters<T>(EntityDefinition entityDefinition, EntityPropertyInfo[] columns, T[] items)
        {
            SqlParameter[] parameters = new SqlParameter[columns.Length];

            for (int i = 0; i < columns.Length; ++i)
            {
                EntityPropertyInfo column = columns[i];
                Array values = Array.CreateInstance(GetArrayElementType(column), items.Length);

                for (int j = 0; j < items.Length; ++j)
                {
                    object? value = entityDefinition.TypeAccessor[items[j], column.PropertyName];
                    values.SetValue(column.DbType == PropertyDbType.Byte && value is not null ? Convert.ToInt16(value) : value, j);
                }

                NpgsqlParameter parameter =
                    new()
                    {
                        ParameterName = $"P{i}",
                        NpgsqlDbType = NpgsqlDbType.Array | GetNpgsqlDbType(column.DbType),
                        Value = values
                    };

                parameters[i] = new SqlParameter(parameter);
            }

            return parameters;
        }

        public static NpgsqlDbType GetNpgsqlDbType(PropertyDbType dbType) =>
            dbType switch
            {
                PropertyDbType.Blob or PropertyDbType.ByteArray => NpgsqlDbType.Bytea,
                PropertyDbType.Boolean => NpgsqlDbType.Boolean,
                PropertyDbType.Byte or PropertyDbType.Short => NpgsqlDbType.Smallint,
                PropertyDbType.Clob => NpgsqlDbType.Text,
                PropertyDbType.DateTime or PropertyDbType.DateTime2 => NpgsqlDbType.Timestamp,
                PropertyDbType.Decimal or PropertyDbType.Numeric => NpgsqlDbType.Numeric,
                PropertyDbType.Double => NpgsqlDbType.Double,
                PropertyDbType.Float => NpgsqlDbType.Real,
                PropertyDbType.Integer => NpgsqlDbType.Integer,
                PropertyDbType.Long => NpgsqlDbType.Bigint,
                PropertyDbType.String => NpgsqlDbType.Varchar,
                _ => throw new NotSupportedException($"The db type {dbType} is not supported by the PostgreSQL provider")
            };

        // A byte has no native PostgreSQL type, it is sent as smallint
        private static Type GetArrayElementType(EntityPropertyInfo column)
        {
            if (column.DbType != PropertyDbType.Byte)
            {
                return column.Type;
            }

            return Nullable.GetUnderlyingType(column.Type) is null ? typeof(short) : typeof(short?);
        }
    }
}
