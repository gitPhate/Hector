using FluentAssertions;

namespace Hector.Data.SqlServer.Tests;

public class SqlServerTests
{
    [Fact]
    public void CreateAsyncDao_SqlServerProvider_ReturnsDao()
    {
        IAsyncDao dao = AsyncDaoFactory.CreateAsyncDao(SqlServerAsyncDao.ProviderName, new("asd", "dbo", false));
        dao.Should().NotBeNull();
    }
}
