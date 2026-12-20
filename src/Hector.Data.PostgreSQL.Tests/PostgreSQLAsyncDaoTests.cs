using System;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Data;
using Hector.Data.PostgreSQL;

namespace Hector.Data.PostgreSQL.Tests
{
    public class PostgreSQLAsyncDaoTests
    {
        private static PostgreSQLAsyncDao NewAsyncDao(bool ignoreEscape = false)
        {
            AsyncDaoOptions options = new("Host=localhost;Database=test", "public", ignoreEscape);
            return new PostgreSQLAsyncDao(options, new PostgreSQLAsyncDaoHelper(ignoreEscape), new PostgreSQLDbConnectionFactory(options.ConnectionString));
        }

        [Fact]
        public void CreateAsyncDao_PostgreSQLProvider_ReturnsPostgreSQLDao()
        {
            IAsyncDao dao = AsyncDaoFactory.CreateAsyncDao(PostgreSQLAsyncDao.ProviderName, new("Host=localhost", "public", false));
            dao.Should().BeOfType<PostgreSQLAsyncDao>();
            dao.DaoHelper.Should().BeOfType<PostgreSQLAsyncDaoHelper>();
        }

        [Fact]
        public async Task ExecuteUpsertAsync_NoPrimaryKey_ThrowsNotSupportedException()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(false);

            Func<Task> action = () => dao.ExecuteUpsertAsync([new NoKeyItem { Code = "A" }]);

            await action.Should().ThrowAsync<NotSupportedException>();
        }
    }
}
