using System.Collections.Generic;
using System.Data.Common;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    public static class Sql
    {
        public static async Task ExecuteAsync(DbConnection connection, string sql)
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }

        public static async Task<int> CountAsync(DbConnection connection, string sql, params (string Name, object Value)[] parameters)
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = sql;

            foreach ((string name, object value) in parameters)
            {
                DbParameter parameter = command.CreateParameter();
                parameter.ParameterName = name;
                parameter.Value = value;
                command.Parameters.Add(parameter);
            }

            object? result = await command.ExecuteScalarAsync();
            return System.Convert.ToInt32(result);
        }
    }
}
