using Hector.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures
{
    /// <summary>Owns a fixture's database lease.</summary>
    public abstract class BaseTestFixture : IAsyncDisposable
    {
        private readonly bool _useEmptyDatabase;
        private readonly ITestDatabaseProvider _databaseProvider;

        private TestDatabaseLease? _lease;
        private bool _setupStarted;
        private bool _providerDisposed;

        public TestContext Context { get; }

        protected BaseTestFixture(TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(databaseProvider);

            Context = context;
            _useEmptyDatabase = useEmptyDatabase;
            _databaseProvider = databaseProvider;
        }

        /// <summary>Leases a database, then seeds and sets up the fixture. It can be called only once.</summary>
        public async ValueTask SetupAsync(Func<IServiceScope> scopeFactory)
        {
            ArgumentNullException.ThrowIfNull(scopeFactory);

            if (_setupStarted)
            {
                throw new InvalidOperationException($"{nameof(SetupAsync)} has already been called on this fixture.");
            }

            _setupStarted = true;

            _lease = await _databaseProvider.AcquireAsync(_useEmptyDatabase).ConfigureAwait(false);
            Context.SetLease(_lease.ConnectionString, _databaseProvider);

            await using (AsyncServiceScope scope = new(scopeFactory()))
            {
                await SeedCoreAsync(scope).ConfigureAwait(false);
            }

            await SetupCoreAsync().ConfigureAwait(false);
        }

        protected virtual ValueTask SeedCoreAsync(IServiceScope scope) => ValueTask.CompletedTask;

        protected virtual ValueTask SetupCoreAsync() => ValueTask.CompletedTask;

        protected internal Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default) =>
            _databaseProvider.ExecuteSqlFileAsync(dao, filePath, cancellationToken);

        protected Dictionary<string, string?> BuildAppConfigurations()
        {
            Dictionary<string, string?> configurations = Context.BuildAppConfigurations();

            foreach (KeyValuePair<string, string?> extra in GetExtraAppConfigurations())
            {
                configurations[extra.Key] = extra.Value;
            }

            return configurations;
        }

        protected virtual IReadOnlyDictionary<string, string?> GetExtraAppConfigurations() => new Dictionary<string, string?>();

        public virtual ValueTask DisposeAsync() => DisposeCoreAsync();

        /// <summary>
        /// Disposes the host, then releases the lease, then disposes the provider when the fixture owns it.
        /// Every step runs even if an earlier one throws.
        /// </summary>
        private protected async ValueTask DisposeCoreAsync(params Func<ValueTask>[] disposeHostSteps)
        {
            List<Exception> exceptions = [];

            foreach (Func<ValueTask> step in (Func<ValueTask>[])[.. disposeHostSteps, ReleaseLeaseAsync, DisposeProviderAsync])
            {
                try
                {
                    await step().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    exceptions.Add(exception);
                }
            }

            if (exceptions.Count == 1)
            {
                ExceptionDispatchInfo.Throw(exceptions[0]);
            }

            if (exceptions.Count > 1)
            {
                throw new AggregateException(exceptions);
            }
        }

        private ValueTask ReleaseLeaseAsync()
        {
            TestDatabaseLease? lease = _lease;
            _lease = null;

            return lease?.DisposeAsync() ?? ValueTask.CompletedTask;
        }

        private ValueTask DisposeProviderAsync()
        {
            if (_providerDisposed || _databaseProvider is not IFixtureOwnedDatabaseProvider ownedProvider)
            {
                return ValueTask.CompletedTask;
            }

            _providerDisposed = true;
            return ownedProvider.DisposeAsync();
        }
    }
}
