using Hector.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Hector.Testing.Fixtures
{
    /// <summary>A <see cref="WebApplicationFactory{TEntryPoint}"/> running against a leased database.</summary>
    public abstract class BaseWebApiFixture<TProgram> : WebApplicationFactory<TProgram>, IAsyncLifetime
        where TProgram : class
    {
        private readonly LeaseFixture _lease;

        private IHost? _host;

        public TestContext Context => _lease.Context;

        public IServiceProvider ServiceProvider => Services;

        protected BaseWebApiFixture(TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider)
        {
            _lease = new LeaseFixture(this, context, useEmptyDatabase, databaseProvider);
        }

        protected virtual void ConfigureTestServices(IServiceCollection services)
        {
        }

        protected virtual ValueTask SeedCoreAsync(IServiceScope scope) => ValueTask.CompletedTask;

        public ValueTask InitializeAsync() => _lease.SetupAsync(() => Services.CreateScope());

        public async Task ExecuteSqlFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            await using AsyncServiceScope scope = Services.CreateAsyncScope();
            IAsyncDao dao = scope.ServiceProvider.GetRequiredService<IAsyncDao>();

            await _lease.ExecuteSqlFileAsync(dao, filePath, cancellationToken).ConfigureAwait(false);
        }

        public override ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);
            return _lease.DisposeAsync(DisposeFactoryAsync, DisposeHostAsync);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Dictionary<string, string?> configurations = Context.BuildAppConfigurations();

            builder.UseConfiguration(new ConfigurationBuilder().AddInMemoryCollection(configurations).Build());
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(configurations));
            builder.UseDefaultServiceProvider(options =>
            {
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            });
            builder.ConfigureTestServices(services =>
            {
                Context.ConfigureServices(services);
                ConfigureTestServices(services);
            });
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            _host = base.CreateHost(builder);
            return _host;
        }

        private ValueTask DisposeFactoryAsync() => base.DisposeAsync();

        // The factory leaves the host undisposed when stopping it throws
        private ValueTask DisposeHostAsync()
        {
            IHost? host = _host;
            _host = null;

            if (host is IAsyncDisposable asyncDisposable)
            {
                return asyncDisposable.DisposeAsync();
            }

            host?.Dispose();
            return ValueTask.CompletedTask;
        }

        private sealed class LeaseFixture(BaseWebApiFixture<TProgram> owner, TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider)
            : BaseTestFixture(context, useEmptyDatabase, databaseProvider)
        {
            public ValueTask DisposeAsync(params Func<ValueTask>[] disposeHostSteps) => DisposeCoreAsync(disposeHostSteps);

            protected override ValueTask SeedCoreAsync(IServiceScope scope) => owner.SeedCoreAsync(scope);
        }
    }
}
