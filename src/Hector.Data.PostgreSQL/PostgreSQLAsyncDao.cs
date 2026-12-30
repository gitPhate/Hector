using Hector.Data.DataReaders;
using Hector.Data.Entities;
using Hector.Data.Queries;
using Npgsql;
using System;
using System.Collections.Generic;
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
    /// Inserts the items with a single binary <c>COPY ... FROM STDIN</c>, so <paramref name="batchSize"/> is ignored.
    /// </summary>
    /// <remarks>
    /// The server does not convert the values of a binary <c>COPY</c>, so the type of every column must match the
    /// <c>DbType</c> of its property. A different type is either rejected or silently stored as a wrong value, and a
    /// <c>DateTime</c> written to a <c>timestamptz</c> column is stored as UTC, ignoring the session time zone.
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
        string columnList = columns.Select(x => DaoHelper.EscapeValue(x.ColumnName)).StringJoin(", ");
        string copyText = $"COPY {Schema}{DaoHelper.EscapeValue(tableName ?? entityDefinition.TableName)} ({columnList}) FROM STDIN (FORMAT BINARY)";

        using DbConnectionContext connectionContext = NewConnectionContext();

        try
        {
            await connectionContext.OpenInTransactionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

            ulong written = await CopyAsync((NpgsqlConnection)connectionContext.DbConnection, copyText, itemsArray, columns, timeoutInSeconds, cancellationToken).ConfigureAwait(false);

            await connectionContext.CommitAsync().ConfigureAwait(false);

            return checked((int)written);
        }
        catch (Exception)
        {
            await connectionContext.RollbackAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            await connectionContext.CloseAsync().ConfigureAwait(false);
        }
    }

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
                object? value = reader.GetValue(ordinals[i]);
                if (value is null)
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
