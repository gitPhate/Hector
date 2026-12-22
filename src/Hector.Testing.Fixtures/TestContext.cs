using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;
using System.Collections.Generic;

namespace Hector.Testing.Fixtures
{
    public sealed class TestContext
    {
        private ITestDatabaseProvider? _databaseProvider;

        /// <summary>Empty until a lease is taken.</summary>
        public string ConnectionString { get; internal set; } = string.Empty;

        public Dictionary<string, string?> Configuration { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string?> BuildAppConfigurations() => new(Configuration, Configuration.Comparer);

        /// <summary>Replaces the application's DAO registrations with ones pointing at the leased database.</summary>
        public void ConfigureServices(IServiceCollection services)
        {
            ArgumentNullException.ThrowIfNull(services);

            if (_databaseProvider is null)
            {
                throw new InvalidOperationException("No database has been leased yet.");
            }

            services.RemoveAll<AsyncDaoOptions>();
            services.RemoveAll<IAsyncDaoHelper>();
            services.RemoveAll<IDbConnectionFactory>();
            services.RemoveAll<IAsyncDao>();

            _databaseProvider.AddAsyncDao(services, ConnectionString);
        }

        internal void SetLease(string connectionString, ITestDatabaseProvider databaseProvider)
        {
            ConnectionString = connectionString;
            _databaseProvider = databaseProvider;
        }
    }
}
