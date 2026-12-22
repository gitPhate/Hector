using Hector.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Hector.Testing.Fixtures
{
    /// <summary>For tests that exercise application services without HTTP.</summary>
    public abstract class BaseServiceFixture(TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider, bool enableLogging = false) : BaseTestFixture(context, useEmptyDatabase, databaseProvider), IAsyncLifetime
    {
        private ServiceProvider? _serviceProvider;

        /// <summary>Available once <see cref="InitializeAsync"/> has built it.</summary>
        public IServiceProvider ServiceProvider =>
            _serviceProvider ?? throw new InvalidOperationException($"The service provider is built by {nameof(InitializeAsync)}.");

        public async ValueTask InitializeAsync()
        {
            await SetupAsync(BuildScope).ConfigureAwait(false);
            await InitializeCoreAsync().ConfigureAwait(false);
        }

        protected virtual ValueTask InitializeCoreAsync() => ValueTask.CompletedTask;

        protected virtual void ConfigureServices(IServiceCollection services, IConfiguration configuration, string connectionString)
        {
        }

        public async Task ExecuteSqlFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            await using AsyncServiceScope scope = ServiceProvider.CreateAsyncScope();
            IAsyncDao dao = scope.ServiceProvider.GetRequiredService<IAsyncDao>();

            await ExecuteSqlFileAsync(dao, filePath, cancellationToken).ConfigureAwait(false);
        }

        public override ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);
            return DisposeCoreAsync(DisposeServiceProviderAsync);
        }

        private IServiceScope BuildScope()
        {
            ServiceCollection services = new();
            IConfiguration configuration =
                new ConfigurationBuilder()
                    .AddInMemoryCollection(BuildAppConfigurations())
                    .Build();

            services.AddSingleton(configuration);
            Context.ConfigureServices(services);

            if (enableLogging)
            {
                services.AddLogging();
            }

            ConfigureServices(services, configuration, Context.ConnectionString);

            _serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            return _serviceProvider.CreateScope();
        }

        private ValueTask DisposeServiceProviderAsync()
        {
            ServiceProvider? serviceProvider = _serviceProvider;
            _serviceProvider = null;

            return serviceProvider?.DisposeAsync() ?? ValueTask.CompletedTask;
        }
    }
}
