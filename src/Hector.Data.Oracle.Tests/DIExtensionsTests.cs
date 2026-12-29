using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;

namespace Hector.Data.Oracle.Tests;

public class DIExtensionsTests
{
    private static void AssertOracleServices(IServiceCollection services)
    {
        using ServiceProvider provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAsyncDao>().Should().BeOfType<OracleAsyncDao>().Which.ConnectionString.Should().Be("cs");
        provider.GetRequiredService<IAsyncDaoHelper>().Should().BeOfType<OracleAsyncDaoHelper>();
        provider.GetRequiredService<IDbConnectionFactory>().Should().BeOfType<OracleDbConnectionFactory>();
    }

    [Fact]
    public void AddOracleAsyncDao_Options_ResolvesTheOracleTypes() =>
        AssertOracleServices(new ServiceCollection().AddOracleAsyncDao(new AsyncDaoOptions("cs", "APP", false)));

    [Fact]
    public void AddOracleAsyncDao_OptionsFromConfiguration_ResolvesTheOracleTypes()
    {
        IConfiguration configuration =
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AsyncDaoOptions:ConnectionString"] = "cs",
                    ["AsyncDaoOptions:Schema"] = "APP",
                    ["AsyncDaoOptions:IgnoreEscape"] = "false"
                })
                .Build();

        AssertOracleServices(new ServiceCollection().AddSingleton(configuration).AddOracleAsyncDao());
    }

    [Fact]
    public void CreateAsyncDao_OracleProvider_ReturnsOracleAsyncDao() =>
        AsyncDaoFactory.CreateAsyncDao(OracleAsyncDao.ProviderName, "cs", "APP").Should().BeOfType<OracleAsyncDao>();
}
