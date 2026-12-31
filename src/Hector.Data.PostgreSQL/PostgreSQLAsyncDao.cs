using Hector.Data.DataReaders;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.Queries;
using Npgsql;
using NpgsqlTypes;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.PostgreSQL;

public class PostgreSQLAsyncDao : BaseAsyncDao
{
    public const string ProviderName = "PostgreSQL";

    public PostgreSQLAsyncDao(AsyncDaoOptions options, IAsyncDaoHelper asyncDaoHelper, IDbConnectionFactory connectionFactory)
        : base(options, asyncDaoHelper, connectionFactory)
    {
    }

    /// <summary>
    /// Inserts the items with a single binary <c>COPY ... FROM STDIN</c>, or with a single
    /// <c>INSERT ... SELECT ... FROM UNNEST</c> when the column types do not allow it, so
    /// <paramref name="batchSize"/> is ignored.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The server does not convert the values of a binary <c>COPY</c>, so it is used only when every column has the type
    /// of the <c>DbType</c> of its property. <c>String</c> and <c>Clob</c> also accept <c>varchar</c>, <c>text</c>,
    /// <c>bpchar</c>, <c>json</c>, <c>xml</c> and enums. Any other column, a domain included, makes the whole call use
    /// <c>UNNEST</c>.
    /// </para>
    /// <para>
    /// <c>UNNEST</c> sends every column as one array parameter: it takes much more client memory, and it fails on very
    /// large volumes (about 1 GB in a single column). It cannot write an enum, <c>json</c> or <c>xml</c> column, so an
    /// entity with one of these and a column that rules out <c>COPY</c> cannot be copied.
    /// </para>
    /// </remarks>
    public override async Task<int> ExecuteBulkCopyAsync<T>(IEnumerable<T> items, string? tableName = null, int batchSize = 0, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
    {
        T[] itemsArray = items.ToArray();
        if (itemsArray.Length == 0)
        {
            return 0;
        }

        EntityDefinition<T> entityDefinition = new();
        EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(entityDefinition);
        string targetTable = tableName ?? entityDefinition.TableName;
        string qualifiedTable = $"{Schema}{DaoHelper.EscapeValue(targetTable)}";
        string[] escapedColumns = columns.Select(x => DaoHelper.EscapeValue(x.ColumnName)).ToArray();

        using DbConnectionContext connectionContext = NewConnectionContext();

        try
        {
            // The copy and the insert are one atomic statement each: a transaction would only add round trips
            await connectionContext.OpenAsync(cancellationToken).ConfigureAwait(false);

            string?[] columnTypes = await ReadColumnTypesAsync(connectionContext, qualifiedTable, escapedColumns, timeoutInSeconds, cancellationToken).ConfigureAwait(false);

            int written;
            if (columns.Zip(columnTypes).All(x => IsCopyCompatible(x.First.DbType, x.Second)))
            {
                string copyText = $"COPY {qualifiedTable} ({escapedColumns.StringJoin(", ")}) FROM STDIN (FORMAT BINARY)";
                ulong copied = await CopyAsync((NpgsqlConnection)connectionContext.DbConnection, copyText, itemsArray, columns, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
                written = checked((int)copied);
            }
            else
            {
                AsyncDaoCommand insert =
                    new
                    (
                        PostgreSQLInsertBuilder.BuildInsertText(DaoHelper, Schema, targetTable, columns),
                        PostgreSQLInsertBuilder.BuildParameters(entityDefinition, columns, itemsArray)
                    );

                using DbCommand command = connectionContext.NewDbCommand(connectionContext.DbConnection, insert, timeoutInSeconds);
                written = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            return written;
        }
        finally
        {
            await connectionContext.CloseAsync().ConfigureAwait(false);
        }
    }

    // One entry per column, null when the column is not found: the copy then reports it. Reading the catalog, unlike
    // selecting from the table, needs no permission on it and takes no lock on it
    private static async Task<string?[]> ReadColumnTypesAsync(DbConnectionContext connectionContext, string qualifiedTable, string[] escapedColumns, int timeoutInSeconds, CancellationToken cancellationToken)
    {
        const string query =
            """
            SELECT
                CASE
                    WHEN t.typtype = 'e' THEN 'enum'
                    WHEN t.typnamespace = 'pg_catalog'::regnamespace THEN t.typname::text
                    WHEN t.oid IS NOT NULL THEN 'other'
                END
            FROM unnest(@columns) WITH ORDINALITY AS c(name, position)
            LEFT JOIN pg_attribute a ON a.attrelid = to_regclass(@table) AND a.attname = (parse_ident(c.name)::name[])[1] AND NOT a.attisdropped
            LEFT JOIN pg_type t ON t.oid = a.atttypid
            ORDER BY c.position
            """;

        AsyncDaoCommand asyncDaoCommand =
            new
            (
                query,
                [
                    new SqlParameter(new NpgsqlParameter<string[]>("columns", escapedColumns)),
                    new SqlParameter(new NpgsqlParameter<string>("table", qualifiedTable))
                ]
            );

        using DbCommand command = connectionContext.NewDbCommand(connectionContext.DbConnection, asyncDaoCommand, timeoutInSeconds);
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        string?[] columnTypes = new string?[escapedColumns.Length];
        for (int i = 0; await reader.ReadAsync(cancellationToken).ConfigureAwait(false); ++i)
        {
            columnTypes[i] = reader.IsDBNull(0) ? null : reader.GetString(0);
        }

        return columnTypes;
    }

    // A binary value is read as the column type, whatever type it was sent as
    private static bool IsCopyCompatible(PropertyDbType dbType, string? columnType) =>
        columnType is null
        || (PostgreSQLInsertBuilder.GetNpgsqlDbType(dbType) switch
        {
            NpgsqlDbType.Varchar or NpgsqlDbType.Text => columnType is "varchar" or "text" or "bpchar" or "json" or "xml" or "enum",
            NpgsqlDbType.Bytea => columnType is "bytea",
            NpgsqlDbType.Boolean => columnType is "bool",
            NpgsqlDbType.Smallint => columnType is "int2",
            NpgsqlDbType.Integer => columnType is "int4",
            NpgsqlDbType.Bigint => columnType is "int8",
            NpgsqlDbType.Real => columnType is "float4",
            NpgsqlDbType.Double => columnType is "float8",
            NpgsqlDbType.Numeric => columnType is "numeric",
            NpgsqlDbType.Timestamp => columnType is "timestamp",
            _ => false
        });

    // Disposing the importer before CompleteAsync cancels the copy
    private static async Task<ulong> CopyAsync<T>(NpgsqlConnection connection, string copyText, T[] items, EntityPropertyInfo[] columns, int timeoutInSeconds, CancellationToken cancellationToken)
        where T : IBaseEntity
    {
        using ArrayDbDataReader<T> reader = new(items);
        int[] ordinals = columns.Select(x => reader.GetOrdinal(x.PropertyName)).ToArray();
        await using NpgsqlBinaryImporter importer = await BeginImportAsync(connection, copyText, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
        importer.Timeout = TimeSpan.FromSeconds(timeoutInSeconds);

        while (reader.Read())
        {
            await importer.StartRowAsync(cancellationToken).ConfigureAwait(false);

            for (int i = 0; i < columns.Length; ++i)
            {
                object value = reader.GetValue(ordinals[i]);
                if (value is DBNull)
                {
                    await importer.WriteNullAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await importer.WriteAsync(value, PostgreSQLInsertBuilder.GetNpgsqlDbType(columns[i].DbType), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        return await importer.CompleteAsync(cancellationToken).ConfigureAwait(false);
    }

    // The importer takes a timeout only once it exists, while starting the copy can wait on a table lock
    private static async Task<NpgsqlBinaryImporter> BeginImportAsync(NpgsqlConnection connection, string copyText, int timeoutInSeconds, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeoutInSeconds > 0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutInSeconds));
        }

        try
        {
            return await connection.BeginBinaryImportAsync(copyText, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NpgsqlException("Timeout while starting the bulk copy", new TimeoutException(exception.Message, exception));
        }
    }

    public override async Task<int> ExecuteUpsertAsync<T>(IEnumerable<T> items, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
    {
        EntityDefinition<T> entityDefinition = new();

        if (entityDefinition.PrimaryKeyFields.Length == 0)
        {
            throw new NotSupportedException($"No primary key fields found in entity type {entityDefinition.Type.FullName}, unable to perform the upsert");
        }

        T[] itemsArray = items.ToArray();
        if (itemsArray.Length == 0)
        {
            return 0;
        }

        EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(entityDefinition);

        string query =
            PostgreSQLInsertBuilder
                .BuildUpsertText(DaoHelper, Schema, tableName ?? entityDefinition.TableName, columns, entityDefinition.PrimaryKeyFields);

        SqlParameter[] parameters = PostgreSQLInsertBuilder.BuildParameters(entityDefinition, columns, itemsArray);

        return await ExecuteNonQueryCoreAsync(new AsyncDaoCommand(query, parameters), null, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
    }

    public override ITransactionalAsyncDao NewTransactionalAsyncDao(DbConnectionContext connectionContext) =>
        new PostgreSQLTransactionalAsyncDao(connectionContext, _options, DaoHelper, _connectionFactory);
}
