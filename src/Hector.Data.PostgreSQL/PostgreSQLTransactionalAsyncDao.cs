namespace Hector.Data.PostgreSQL
{
    public class PostgreSQLTransactionalAsyncDao : PostgreSQLAsyncDao, ITransactionalAsyncDao
    {
        public DbConnectionContext ConnectionContext { get; }

        public PostgreSQLTransactionalAsyncDao(DbConnectionContext parentConnectionContext, AsyncDaoOptions options, IAsyncDaoHelper asyncDaoHelper, IDbConnectionFactory connectionFactory)
            : base(options, asyncDaoHelper, connectionFactory)
        {
            ConnectionContext = new DbConnectionContext(connectionFactory, parentConnectionContext);
        }

        protected override DbConnectionContext NewConnectionContext() => ConnectionContext;
    }
}
