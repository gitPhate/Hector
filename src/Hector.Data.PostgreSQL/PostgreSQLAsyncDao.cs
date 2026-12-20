using Hector.Data.Entities;
using Hector.Data.Queries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.PostgreSQL
{
    public class PostgreSQLAsyncDao : BaseAsyncDao
    {
        public const string ProviderName = "PostgreSQL";

        public PostgreSQLAsyncDao(AsyncDaoOptions options, IAsyncDaoHelper asyncDaoHelper, IDbConnectionFactory connectionFactory)
            : base(options, asyncDaoHelper, connectionFactory)
        {
        }

        /// <summary>
        /// Inserts the items with a single <c>INSERT ... SELECT ... FROM UNNEST(...)</c>, so <paramref name="batchSize"/> is ignored.
        /// </summary>
        public override async Task<int> ExecuteBulkCopyAsync<T>(IEnumerable<T> items, string? tableName = null, int batchSize = 0, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
        {
            T[] itemsArray = items.ToArray();
            if (itemsArray.Length == 0)
            {
                return 0;
            }

            EntityDefinition<T> entityDefinition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(entityDefinition);

            string query = PostgreSQLInsertBuilder.BuildInsertText(DaoHelper, Schema, tableName ?? entityDefinition.TableName, columns);
            SqlParameter[] parameters = PostgreSQLInsertBuilder.BuildParameters(entityDefinition, columns, itemsArray);

            return await ExecuteNonQueryCoreAsync(new AsyncDaoCommand(query, parameters), null, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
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
}
