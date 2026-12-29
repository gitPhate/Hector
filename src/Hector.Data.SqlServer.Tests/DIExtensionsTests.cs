using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;

namespace Hector.Data.SqlServer.Tests;

public class DIExtensionsTests
{
    private static void AssertSqlServerServices(IServiceCollection services)
    {
        using ServiceProvider provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAsyncDao>().Should().BeOfType<SqlServerAsyncDao>().Which.ConnectionString.Should().Be("cs");
        provider.GetRequiredService<IAsyncDaoHelper>().Should().BeOfType<SqlServerAsyncDaoHelper>();
        provider.GetRequiredService<IDbConnectionFactory>().Should().BeOfType<SqlServerDbConnectionFactory>();
    }

    [Fact]
    public void AddSqlServerAsyncDao_Options_ResolvesTheSqlServerTypes() =>
        AssertSqlServerServices(new ServiceCollection().AddSqlServerAsyncDao(new AsyncDaoOptions("cs", "dbo", false)));

    [Fact]
    public void AddSqlServerAsyncDao_OptionsFromConfiguration_ResolvesTheSqlServerTypes()
    {
        IConfiguration configuration =
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AsyncDaoOptions:ConnectionString"] = "cs",
                    ["AsyncDaoOptions:Schema"] = "dbo",
                    ["AsyncDaoOptions:IgnoreEscape"] = "false"
                })
                .Build();

        AssertSqlServerServices(new ServiceCollection().AddSingleton(configuration).AddSqlServerAsyncDao());
    }

    [Fact]
    public void CreateAsyncDao_SqlServerProvider_ReturnsSqlServerAsyncDao() =>
        AsyncDaoFactory.CreateAsyncDao(SqlServerAsyncDao.ProviderName, "cs", "dbo").Should().BeOfType<SqlServerAsyncDao>();
}
