using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data
{
    public record DbConnectionModel(DbConnection DbConnection, DbTransaction? DbTransaction) : IDisposable
    {
        public bool IsTransactional => DbTransaction != null;

#pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously
        public async ValueTask CommitAsync()
        {
            await (DbTransaction?.CommitAsync() ?? Task.CompletedTask).ConfigureAwait(false);
        }

        public async ValueTask RollbackAsync()
        {
            await (DbTransaction?.RollbackAsync() ?? Task.CompletedTask).ConfigureAwait(false);
        }

        public async ValueTask CloseAsync()
        {
            await DbConnection.CloseAsync().ConfigureAwait(false);
        }

#pragma warning restore CS1998 // Async method lacks 'await' operators and will run synchronously

        public void Dispose()
        {
            DbConnection.Dispose();
            DbTransaction?.Dispose();
        }
    }

    public interface IDbConnectionFactory
    {
        DbConnection NewDbConnection();
        Task<DbConnectionModel> OpenAsync
        (
            IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
            bool startTransaction = true,
            CancellationToken cancellationToken = default
        );
    }

    public abstract class BaseDbConnectionFactory(string connectionString) : IDbConnectionFactory
    {
        public string ConnectionString { get; } = connectionString;

        public abstract DbConnection NewDbConnection();

        public async Task<DbConnectionModel> OpenAsync
        (
            IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
            bool startTransaction = true,
            CancellationToken cancellationToken = default
        )
        {
            DbConnection connection = NewDbConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            DbTransaction? transaction = startTransaction ? await connection.BeginTransactionAsync(isolationLevel, cancellationToken).ConfigureAwait(false) : null;

            return new DbConnectionModel(connection, transaction);
        }
    }
}
