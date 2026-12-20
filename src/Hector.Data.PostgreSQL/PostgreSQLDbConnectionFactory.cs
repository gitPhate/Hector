using Npgsql;
using System.Data.Common;

namespace Hector.Data.PostgreSQL
{
    public class PostgreSQLDbConnectionFactory(string connectionString) : BaseDbConnectionFactory(connectionString)
    {
        public override DbConnection NewDbConnection() => new NpgsqlConnection(ConnectionString);
    }
}
