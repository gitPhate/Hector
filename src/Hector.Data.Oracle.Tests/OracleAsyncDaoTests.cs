using FluentAssertions;

namespace Hector.Data.Oracle.Tests;

public class OracleAsyncDaoTests
{
    [Fact]
    public void CreateAsyncDao_OracleProvider_ReturnsOracleAsyncDao()
    {
        IAsyncDao dao = AsyncDaoFactory.CreateAsyncDao(OracleAsyncDao.ProviderName, new("asd", "dbo", false));
        dao.Should().BeOfType<OracleAsyncDao>();
    }
}
