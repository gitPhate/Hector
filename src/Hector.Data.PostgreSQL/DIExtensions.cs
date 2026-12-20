using Hector.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hector.Data.PostgreSQL
{
    public static class DIExtensions
    {
        public static IServiceCollection AddPostgreSQLAsyncDao(this IServiceCollection services, AsyncDaoOptions? options = null)
        {
            if (options is not null)
            {
                services = services.AddSingleton(options);
            }
            else
            {
                services = services.AddSingletonOption<AsyncDaoOptions>();
            }

            return
                services
                    .AddSingleton<IAsyncDaoHelper, PostgreSQLAsyncDaoHelper>
                    (provider =>
                    {
                        AsyncDaoOptions options = provider.GetRequiredService<AsyncDaoOptions>();
                        return new PostgreSQLAsyncDaoHelper(options.IgnoreEscape);
                    })
                    .AddSingleton<IDbConnectionFactory, PostgreSQLDbConnectionFactory>(provider =>
                    {
                        AsyncDaoOptions asyncDaoOptions = provider.GetRequiredService<AsyncDaoOptions>();
                        return new PostgreSQLDbConnectionFactory(asyncDaoOptions.ConnectionString);
                    })
                    .AddSingleton<IAsyncDao, PostgreSQLAsyncDao>();
        }
    }
}
