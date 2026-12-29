using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;

namespace Hector.Data.PostgreSQL.Tests;

public class DIExtensionsTests
{
    private static void AssertPostgreSQLServices(IServiceCollection services)
    {
        using ServiceProvider provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAsyncDao>().Should().BeOfType<PostgreSQLAsyncDao>().Which.ConnectionString.Should().Be("cs");
        provider.GetRequiredService<IAsyncDaoHelper>().Should().BeOfType<PostgreSQLAsyncDaoHelper>();
        provider.GetRequiredService<IDbConnectionFactory>().Should().BeOfType<PostgreSQLDbConnectionFactory>();
    }

    [Fact]
    public void AddPostgreSQLAsyncDao_Options_ResolvesThePostgreSQLTypes() =>
        AssertPostgreSQLServices(new ServiceCollection().AddPostgreSQLAsyncDao(new AsyncDaoOptions("cs", "public", false)));

    [Fact]
    public void AddPostgreSQLAsyncDao_OptionsFromConfiguration_ResolvesThePostgreSQLTypes()
    {
        IConfiguration configuration =
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AsyncDaoOptions:ConnectionString"] = "cs",
                    ["AsyncDaoOptions:Schema"] = "public",
                    ["AsyncDaoOptions:IgnoreEscape"] = "false"
                })
                .Build();

        AssertPostgreSQLServices(new ServiceCollection().AddSingleton(configuration).AddPostgreSQLAsyncDao());
    }

    [Fact]
    public void CreateAsyncDao_PostgreSQLProvider_ReturnsPostgreSQLAsyncDao() =>
        AsyncDaoFactory.CreateAsyncDao(PostgreSQLAsyncDao.ProviderName, "cs", "public").Should().BeOfType<PostgreSQLAsyncDao>();
}
