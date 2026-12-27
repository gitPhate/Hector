# Hector.Testing: integration test harness

## Purpose

Applications built on Hector need the same infrastructure in their integration tests: a real database in a
container, a private copy of it per fixture, a DAO wired to that copy in place of the production one,
and fixtures that build either a plain service provider or an ASP.NET host on top of it. This spec defines
that harness as four new Hector packages.

`Hector.Testing` is also the base package for test libraries in general: the shared test utilities
(xUnit helpers, trait constants, test doubles such as `NoOpMemoryCache`) live there, and new ones are added
there rather than in each test project.

The harness is ported from an internal one built on `Kyklos.Kernel.Data.Async`. The port replaces Kyklos
with `Hector.Data` and splits the code per database provider, as `Hector.Data` does. This spec defines the
whole API and behaviour, so the implementation does not depend on the original code.

## Scope

In scope:

- The base test package: xUnit helpers, trait constants, test doubles.
- The provider-agnostic fixtures: database leases, test context, service and web API fixtures.
- PostgreSQL and SQL Server providers: Testcontainers wrapper, dedicated and shared database providers,
  SQL fixture file runner.
- The test projects for the four packages.

Out of scope:

- An Oracle provider. `Hector.Data.Oracle` exists; `Hector.Testing.Fixtures.Oracle` can follow with the same shape.
- Applications with more than one DAO (keyed services, typed wrappers): only the single `IAsyncDao`
  registration made by `Add<Provider>AsyncDao` is replaced.

## Packages

| Package | Contents | References |
|---|---|---|
| `Hector.Testing` | `TestTraits`, `Support/NoOpMemoryCache`, `Support/NonSeekableStream`, `Xunit/XunitReflectionSerializer` | `xunit.v3.extensibility.core`, `Microsoft.Extensions.Caching.Abstractions` |
| `Hector.Testing.Fixtures` | `ITestDatabaseProvider`, `IFixtureOwnedDatabaseProvider`, `TestDatabaseLease`, `TestContext`, `BaseTestFixture`, `BaseServiceFixture`, `BaseWebApiFixture<TProgram>` | `Hector.Testing`, `Hector.Data`; framework `Microsoft.AspNetCore.App`; `Microsoft.AspNetCore.Mvc.Testing` |
| `Hector.Testing.Fixtures.PostgreSQL` | `PostgreSQLTestContainer`, `PostgreSQLDatabaseOptions`, `PostgreSQLFixtureRunner`, `DedicatedPostgreSQLDatabaseProvider`, `SharedPostgreSQLTestServer` | `Hector.Testing.Fixtures`, `Hector.Data.PostgreSQL`; `Testcontainers.PostgreSql` |
| `Hector.Testing.Fixtures.SqlServer` | `SqlServerTestContainer`, `SqlServerDatabaseOptions`, `SqlServerFixtureRunner`, `DedicatedSqlServerDatabaseProvider`, `SharedSqlServerTestServer` | `Hector.Testing.Fixtures`, `Hector.Data.SqlServer`; `Testcontainers.MsSql` |

Namespaces follow the package and folder: `Hector.Testing`, `Hector.Testing.Support`, `Hector.Testing.Xunit`,
`Hector.Testing.Fixtures`, `Hector.Testing.Fixtures.PostgreSQL`, `Hector.Testing.Fixtures.SqlServer`.

`Hector.Testing` stays light (decision 6): a test library that needs neither a database nor HTTP references
it without pulling in `Hector.Data` or ASP.NET Core.

A consumer references only the provider package it needs: no second container image, driver or
Testcontainers module comes along.

## From Kyklos to Hector.Data

| Kyklos | Hector.Data |
|---|---|
| `Kyklos.Kernel.Data.Async.IAsyncDao` | `Hector.Data.IAsyncDao` |
| `dao.DoInTransactionAsync(action, cancellationToken: ct)` | `dao.ExecuteInTransactionAsync(action, cancellationToken: ct)` |
| `transactionDao.ExecuteNonQueryAsync(sql, cancellationToken: ct)` | same call on `ITransactionalAsyncDao` |
| DAO built by a reflection factory from a provider name and a schema | each provider package builds its DAO directly (see `AddAsyncDao`) |
| DAO registered as scoped | DAO and its dependencies registered as singletons, as `Add<Provider>AsyncDao` does |

## Hector.Testing

The base package for test libraries. New shared test utilities go here.

- `TestTraits`: `Category = "Category"`, `Categories.Integration = "Integration"`, for
  `[Trait(TestTraits.Category, TestTraits.Categories.Integration)]` (decision 6).
- `Support.NoOpMemoryCache`: an `IMemoryCache` that stores nothing. `TryGetValue` always returns `false`;
  `CreateEntry` returns an entry whose commit is a no-op. For tests that must not share cache state.
- `Support.NonSeekableStream`: a forward-only view over another stream, for tests of code that must not seek.
- `Xunit.XunitReflectionSerializer<T>(object instance)` and `Xunit.XunitSerializableBase<TSelf>`:
  `IXunitSerializable` by reflection over the public instance properties that are readable, writable and
  not indexers. Properties are processed in name order; when a derived type hides a property, the most
  derived declaration wins.

## Hector.Testing.Fixtures

### `ITestDatabaseProvider` and `TestDatabaseLease`

```csharp
public interface ITestDatabaseProvider
{
    Task<TestDatabaseLease> AcquireAsync(bool useEmptyDatabase, CancellationToken cancellationToken = default);
    void AddAsyncDao(IServiceCollection services, string connectionString);
    Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default);
}

/// A provider whose lifetime is the fixture's: the fixture disposes it.
public interface IFixtureOwnedDatabaseProvider : ITestDatabaseProvider, IAsyncDisposable;

public sealed class TestDatabaseLease(string connectionString, Func<ValueTask> releaseAsync) : IAsyncDisposable
{
    public string ConnectionString { get; }
    public ValueTask DisposeAsync(); // runs releaseAsync
}
```

- `AcquireAsync(true)` hands out a prepared empty database; `AcquireAsync(false)` one restored from the
  configured dump, then prepared. Disposing the lease returns the database to its provider.
- `AddAsyncDao` registers the provider's `Hector.Data` services against `connectionString`, by calling
  `services.Add<Provider>AsyncDao(new AsyncDaoOptions(connectionString, Schema, IgnoreEscape))` with the
  schema and escape setting of the provider options. No reflection, no provider-name string.
- `ExecuteSqlFileAsync` runs a SQL fixture file with the provider's semantics (see the fixture runners).
- Ownership is declared by the provider type, not by the fixture: the dedicated providers implement
  `IFixtureOwnedDatabaseProvider`, the shared servers (assembly fixtures used by many classes) do not.

### `TestContext`

```csharp
public sealed class TestContext
{
    public string ConnectionString { get; internal set; }       // empty until a lease is taken
    public Dictionary<string, string?> Configuration { get; }
    public Dictionary<string, string?> BuildAppConfigurations(); // snapshot
    public void ConfigureServices(IServiceCollection services);
}
```

- `BuildAppConfigurations` returns a copy: changes to it do not reach `Configuration`.
- `ConfigureServices` throws `InvalidOperationException` before a lease is taken. After it, it removes every
  registration of `AsyncDaoOptions`, `IAsyncDaoHelper`, `IDbConnectionFactory` and `IAsyncDao`, then calls
  the leasing provider's `AddAsyncDao` with the leased connection string. All four are replaced, not only
  `IAsyncDao`: an application service that reads `AsyncDaoOptions.ConnectionString` must also see the test
  database.
- The fixture sets the connection string and the leasing provider through an internal method when it
  takes the lease.

### `BaseTestFixture`

Owns a fixture's lease. Application fixtures derive from it (or from the two fixtures below) to seed and
configure.

```csharp
protected BaseTestFixture(TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider);
public TestContext Context { get; }
public ValueTask SetupAsync(Func<IServiceScope> scopeFactory);
protected virtual ValueTask SeedCoreAsync(IServiceScope scope);
protected virtual ValueTask SetupCoreAsync();
protected internal Task ExecuteSqlFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default);
protected Dictionary<string, string?> BuildAppConfigurations();
protected virtual IReadOnlyDictionary<string, string?> GetExtraAppConfigurations();
public virtual ValueTask DisposeAsync();
```

- `null` context or provider: `ArgumentNullException`.
- `SetupAsync` acquires the lease, publishes the connection string on `Context` **before** calling
  `scopeFactory` (so service registrations can capture it), then runs `SeedCoreAsync` in that scope, then
  `SetupCoreAsync`. A second call throws `InvalidOperationException` (fix 1).
- `BuildAppConfigurations` returns the context configuration with `GetExtraAppConfigurations` applied on
  top: an extra key overrides the context value.
- `DisposeAsync` releases the lease, then disposes the provider when it is an
  `IFixtureOwnedDatabaseProvider`; any other provider is left alone, even if `IAsyncDisposable`. Disposing
  before `SetupAsync` does not throw.

There are no constructor overloads taking provider options: the core cannot reference the providers. A
fixture with a dedicated container passes the provider, and disposes it because of its type:

```csharp
public sealed class OrdersFixture() : BaseServiceFixture(
    new TestContext(),
    useEmptyDatabase: true,
    new DedicatedPostgreSQLDatabaseProvider(new PostgreSQLDatabaseOptions("orders")));
```

### `BaseServiceFixture`

For tests that exercise application services without HTTP. Derives from `BaseTestFixture`, implements
xUnit's `IAsyncLifetime`.

```csharp
protected BaseServiceFixture(TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider, bool enableLogging = false);
public IServiceProvider ServiceProvider { get; }
public ValueTask InitializeAsync();
protected virtual ValueTask InitializeCoreAsync();
protected virtual void ConfigureServices(IServiceCollection services, IConfiguration configuration, string connectionString);
public Task ExecuteSqlFileAsync(string filePath, CancellationToken cancellationToken = default);
```

- `ServiceProvider` before `InitializeAsync` completes: `InvalidOperationException`.
- `InitializeAsync` runs `SetupAsync`, whose scope factory builds the service provider: an
  `IConfiguration` from `BuildAppConfigurations` registered as singleton, then `Context.ConfigureServices`,
  then `AddLogging()` when `enableLogging`, then `ConfigureServices` with the leased connection string.
  The provider is built with `ValidateOnBuild` and `ValidateScopes`, so a captive dependency fails
  initialization. `InitializeCoreAsync` runs last.
- `ExecuteSqlFileAsync` resolves `IAsyncDao` in a new scope and runs the file through the provider.
- `DisposeAsync` disposes the service provider **before** releasing the lease (fix 2).

### `BaseWebApiFixture<TProgram>`

A `WebApplicationFactory<TProgram>` for HTTP tests, implementing `IAsyncLifetime`.

```csharp
protected BaseWebApiFixture(TestContext context, bool useEmptyDatabase, ITestDatabaseProvider databaseProvider);
public TestContext Context { get; }
public IServiceProvider ServiceProvider { get; } // Services
protected virtual void ConfigureTestServices(IServiceCollection services);
protected virtual ValueTask SeedCoreAsync(IServiceScope scope);
public ValueTask InitializeAsync();
public Task ExecuteSqlFileAsync(string filePath, CancellationToken cancellationToken = default);
```

- The lease is acquired before the host is built; the host is built lazily on the first access to
  `Services`, inside `InitializeAsync`.
- `BuildAppConfigurations` is added to both the host and the app configuration.
- Test services: `Context.ConfigureServices`, then `ConfigureTestServices`, so a test can still override
  any registration. The default service provider validates scopes and on build.
- `InitializeAsync`: acquire the lease, build the host, then run `SeedCoreAsync` in a new scope.
- `DisposeAsync` stops and disposes the host **before** releasing the lease (fix 2).

## Hector.Testing.Fixtures.PostgreSQL

### `PostgreSQLTestContainer`

```csharp
public sealed record PostgreSQLTestContainerOptions(string DatabaseName)
{
    public string Image { get; init; } = "postgres:18-alpine";
    public string Username { get; init; } = "postgres";
    public string Password { get; init; } = "Test123!";
    public int? DebugPort { get; init; } = 65473;
    public string? DumpFolder { get; init; } // host folder mounted read-only (decision 11)
}
```

- The container runs with `fsync=off`, `synchronous_commit=off`, `full_page_writes=off`.
- With a debugger attached and `DebugPort` set, it binds that host port (a stable address for a client);
  otherwise a random port, so parallel runs do not collide.
- `ConnectionString` targets `DatabaseName`; `ConnectionStringFor(databaseName, pooling = true)` targets
  any database in the container, with `IncludeErrorDetail = true`.
- `CreateDatabaseAsync(name)`, `DropDatabaseAsync(name)` (`DROP DATABASE IF EXISTS … WITH (FORCE)`, so open
  sessions do not block it), `CloneDatabaseAsync(template, target)` (terminates other sessions on the
  template, then `CREATE DATABASE target TEMPLATE template STRATEGY = FILE_COPY`, decision 12). Identifiers are double-quoted with embedded
  quotes doubled. Maintenance commands run on the `postgres` database without pooling.
- `RestoreDatabaseDumpAsync(dumpFilePath, databaseName)` brings the file into the container (never loaded
  into memory: decision 11) and runs
  `pg_restore --no-owner --no-privileges --disable-triggers` as `Username` (fix 3). A non-zero exit code
  throws `InvalidOperationException` carrying stderr. Blank arguments: `ArgumentException`.
- `StartAsync`, `DisposeAsync` start and remove the container.
- `internal BackupDatabaseAsync(databaseName, dumpFilePath)` runs `pg_dump -Fc` inside the container and
  copies the dump to `dumpFilePath` on the host. It exists only for the restore tests (decision 10);
  `InternalsVisibleTo` exposes it to `Hector.Testing.Fixtures.PostgreSQL.Tests`.

### `PostgreSQLDatabaseOptions`

```csharp
public sealed record PostgreSQLDatabaseOptions(string ContainerDatabaseName)
{
    public Func<string, CancellationToken, Task>? PrepareDatabaseAsync { get; init; } // gets a connection string
    public string? DumpFilePath { get; init; }   // pg_restore-compatible dump
    public string Schema { get; init; } = "public";
    public bool IgnoreEscape { get; init; }
    public PostgreSQLTestContainerOptions ContainerOptions { get; init; } = new(ContainerDatabaseName);
}
```

`PrepareDatabaseAsync` runs after the dump restore, or on the empty database.

### `PostgreSQLFixtureRunner`

`static Task ExecuteFileAsync(IAsyncDao dao, string filePath, CancellationToken cancellationToken = default)`

- `null` dao: `ArgumentNullException`.
- Everything runs in one `ExecuteInTransactionAsync`: first `SET session_replication_role = 'replica';`
  (no triggers, no foreign-key checks, so rows can be inserted in any order), then each statement of the
  file, then `SET session_replication_role = 'origin';`. Nothing runs on the outer DAO.
- Statements: lines starting with `--`, lines starting with `\` (psql meta-commands) and blank lines are
  skipped; the other lines accumulate until a line whose trimmed end is `;`. A statement left without a
  terminating `;` at the end of the file is executed too (fix 4).
- A failing statement propagates its exception; `ExecuteInTransactionAsync` rolls the transaction back.

### `DedicatedPostgreSQLDatabaseProvider`

`sealed`, `IFixtureOwnedDatabaseProvider`. One container per fixture, disposed with it.

- `AcquireAsync` starts the container; when `useEmptyDatabase` is `false`, restores the dump into
  `ContainerDatabaseName` (missing `DumpFilePath`: `InvalidOperationException`); then runs
  `PrepareDatabaseAsync`. The lease points at `ContainerDatabaseName`; releasing it does nothing.
- `AddAsyncDao` uses `AddPostgreSQLAsyncDao`; `ExecuteSqlFileAsync` uses `PostgreSQLFixtureRunner`.
- `DisposeAsync` removes the container.

### `SharedPostgreSQLTestServer`

`abstract`, `ITestDatabaseProvider`, `IAsyncDisposable`. One container per test assembly: a consumer derives
a parameterless type and registers it as an xUnit v3 assembly fixture.

- The container starts lazily, on the first `AcquireAsync`, under a gate.
- Two templates, `tpl_empty` and `tpl_dump`, each built once and lazily under the same gate: create,
  restore the dump (for `tpl_dump`; missing `DumpFilePath`: `InvalidOperationException`), then
  `PrepareDatabaseAsync` on a non-pooled connection.
- A template build that fails drops the half-built template (best effort) and forgets it, so the next
  `AcquireAsync` rebuilds it from scratch instead of failing on "already exists"; the original exception
  propagates.
- Each `AcquireAsync` clones the template into `test_<n>` (`n` from an atomic counter). A clone failing
  with `ObjectInUse` is retried up to 3 attempts, waiting `200 ms × attempt`. The lease drops the database.
- `DisposeAsync` removes the container if it was started, and disposes the gate.

## Hector.Testing.Fixtures.SqlServer

Same shape as PostgreSQL; only the differences are listed.

- `SqlServerTestContainerOptions(DatabaseName)`: `Image = "mcr.microsoft.com/mssql/server:2022-latest"`,
  `Password = "Test123!"`, `DebugPort = 61433`, `DumpFolder` as PostgreSQL. The Testcontainers module creates `DatabaseName` at start.
- Connection strings set `Encrypt = false`, `TrustServerCertificate = true`. Maintenance commands run on
  `master` without pooling. Identifiers are bracket-quoted (`]` doubled), literals escape `'`.
- `DropDatabaseAsync`: if the database exists, `SET SINGLE_USER WITH ROLLBACK IMMEDIATE`, then drop.
- `RestoreDatabaseDumpAsync(bakFilePath, databaseName)` brings the `.bak` (as PostgreSQL) to
  `/var/opt/mssql/backup/test-database.bak`, reads `RESTORE FILELISTONLY`, drops the target, and restores
  with a `MOVE` per file to `/var/opt/mssql/data/<db>_<i>.<mdf|ndf|ldf>`, `REPLACE, RECOVERY`. A backup
  with no files: `InvalidOperationException`.
- `CloneDatabaseAsync(source, target)`: `BACKUP DATABASE … WITH COPY_ONLY, INIT, CHECKSUM` to a file named
  after the target, restored as above. The backup file is deleted from the container after the restore
  (fix 5).
- `internal BackupDatabaseAsync(databaseName, bakFilePath)`: `BACKUP DATABASE … WITH COPY_ONLY, INIT` inside
  the container, file copied to the host; for the restore tests only, like PostgreSQL's.
- `SqlServerDatabaseOptions`: `DumpFilePath` is a `.bak`; `Schema` defaults to `dbo`.
- `SqlServerFixtureRunner`: before the file, suspends triggers and constraints with
  `EXEC sp_MSforeachtable 'ALTER TABLE ? DISABLE TRIGGER ALL';` then
  `EXEC sp_MSforeachtable 'ALTER TABLE ? NOCHECK CONSTRAINT ALL';`; after it, restores them with
  `EXEC sp_MSforeachtable 'ALTER TABLE ? WITH CHECK CHECK CONSTRAINT ALL';` (re-validating existing rows)
  then `EXEC sp_MSforeachtable 'ALTER TABLE ? ENABLE TRIGGER ALL';`. Same contract as PostgreSQL: the
  file's rows go in as they are, with no constraint or trigger firing (decision 8). Lines starting with
  `\` are not skipped.
- `SharedSqlServerTestServer`: each template is backed up once, under the gate, right after it is built;
  `AcquireAsync` restores that backup into `test_<n>` (concurrent restores read the same file). No clone
  retry (fix 5).

## Fixes over the ported harness

| # | Where | Behaviour in the ported code | Expected |
|---|---|---|---|
| 1 | `BaseTestFixture.SetupAsync` | "Call exactly once" is only documented: a second call acquires a second lease and the first one is never released. | A second call throws `InvalidOperationException`, before acquiring anything, also after a first call that failed halfway (no silent no-op: a fixture left unseeded must not pass as ready). A lease taken by a failed call is released by `DisposeAsync`. |
| 2 | `BaseServiceFixture.DisposeAsync`, `BaseWebApiFixture.DisposeAsync` | The lease is released (the database dropped) first, then the service provider or host is disposed: a hosted service or disposable that touches the database on shutdown finds it gone. | Service provider / host first, then the lease, then the owned provider. Every step runs even if an earlier one throws: one failure propagates as is, several as an `AggregateException` holding them all, so the database and the container are always cleaned up. |
| 3 | `PostgreSQLTestContainer.RestoreDatabaseDumpAsync` | `pg_restore` runs as `postgres` whatever `Username` is configured. | Runs as `Username`. |
| 4 | `PostgreSQLFixtureRunner`, `SqlServerFixtureRunner` | A last statement without a terminating `;` is silently dropped. | It is executed, as `psql -f` does at end of file. A truncated file then runs a partial statement, which fails and rolls the whole file back. |
| 5 | `SqlServerTestContainer.CloneDatabaseAsync` | Each clone leaves its backup file in the container: disk use grows with every leased database. Each shared-server acquire also makes a full backup of a template that never changes. | `CloneDatabaseAsync` deletes its temporary backup after the restore. The shared server backs a template up once, when it is built (again if it is rebuilt), and each acquire only restores from that file; it goes away with the container. |

## Tests

Rules from [docs/architecture/testing.md](../architecture/testing.md): one test project per package,
`Method_Scenario_Expected` names, FluentAssertions, no trait on unit tests, Docker tests in
`IntegrationTests/` with `[Trait("Category", "Integration")]`. The ported tests are rewritten to these rules;
`ThrowAsync<Exception>` becomes the exact type.

### `Hector.Testing.Tests` (unit)

| Class | Behaviours |
|---|---|
| `NoOpMemoryCache` | A value set through `Set` is not returned by `TryGetValue`; `Remove` on a missing key does not throw. |
| `XunitReflectionSerializer` | Round trip of a DTO restores every public read/write property (`BeEquivalentTo`). Read-only properties are not serialized. A property hidden in a derived type is serialized once, from the derived declaration. Uses a dictionary-backed `IXunitSerializationInfo`. |
### `Hector.Testing.Fixtures.Tests` (unit)

The database provider is an NSubstitute substitute whose lease records its release.

| Class | Behaviours |
|---|---|
| `TestContext` | `ConfigureServices` before a lease: `InvalidOperationException`. After it: the application's `IAsyncDao`, `AsyncDaoOptions`, `IAsyncDaoHelper`, `IDbConnectionFactory` registrations are gone and `AddAsyncDao` was called with the leased connection string (the call is the behaviour). `BuildAppConfigurations` returns a snapshot that does not write through. |
| `BaseTestFixture` | Connection string visible on `Context` when seeding runs. Seed runs before the setup hook. Second `SetupAsync`: `InvalidOperationException`, one lease only (fix 1). Extra configuration overrides the context's, other keys kept (`Equal` on the whole dictionary). Dispose releases the lease once. An `IFixtureOwnedDatabaseProvider` is disposed; a plain `IAsyncDisposable` provider is not. Dispose before setup does not throw. `null` context / provider: `ArgumentNullException` with the parameter name. |
| `BaseServiceFixture` | `ServiceProvider` before init: `InvalidOperationException`. `ConfigureServices` receives the leased connection string and sees the context configuration. A singleton capturing a scoped service: `InitializeAsync` throws `AggregateException`. `ILoggerFactory` registered only with `enableLogging`. Dispose disposes the service provider, and before the lease release (recorded order, fix 2). A singleton whose `Dispose` throws: the lease is still released and the owned provider disposed, and that exception propagates. `ExecuteSqlFileAsync` hands the provider the DI-resolved DAO and the path. `InitializeCoreAsync` runs after seeding. |
| `BaseWebApiFixture` | Against the test web app (decision 7): the resolved `IAsyncDao` is the one `AddAsyncDao` registered. `ConfigureTestServices` overrides an application registration. Context configuration is visible in the app's `IConfiguration`. `SeedCoreAsync` runs after the lease, in a scope. Dispose stops the host before releasing the lease (an `IHostedService` stop and the release are recorded in order, fix 2). |

### `Hector.Testing.Fixtures.Tests.Shared` (shared, not packable)

Abstract test classes holding the behaviours every provider must show (decision 9). Each provider test
project derives one class per base and supplies the provider-specific parts.

| Base | Provider supplies | Behaviours |
|---|---|---|
| `SharedTestServerTestsBase` | a server factory taking a preparation delegate, a `DbConnection` factory, the database name from a connection string, a "count databases named `@name`" query | the shared-server rows below |
| `FixtureRunnerTestsBase` | the suspend and resume statements, the runner call | the unit runner rows below, except provider-only cases (psql meta-commands) |
| `FixtureRunnerIntegrationTestsBase` | a dedicated provider | the child-before-parent integration case |
| `DumpRestoreIntegrationTestsBase` | a dump file of a database holding table `items` with one row, made through the internal `BackupDatabaseAsync` of a separate container; shared and dedicated providers built with that `DumpFilePath` | Shared server: `AcquireAsync(false)` returns a database holding the row; two such leases are isolated; `PrepareDatabaseAsync` runs after the restore and sees `items`. Dedicated provider: `AcquireAsync(false)` returns the container database holding the row. |

The `[Trait]` sits on each derived class, so the integration filter sees it.

### `Hector.Testing.Fixtures.PostgreSQL.Tests`

| Class | Kind | Behaviours |
|---|---|---|
| `PostgreSQLFixtureRunner` | unit | Statements wrapped by the suspend/resume statements, in order. Multi-line statement joined up to the `;`. Comments and blank lines skipped. psql meta-commands skipped. Last statement without `;` executed (fix 4). Everything inside one `ExecuteInTransactionAsync`, nothing on the outer DAO. A failing statement propagates its exception. `null` dao: `ArgumentNullException`. |
| `SharedPostgreSQLTestServerIntegrationTests` | integration | Four concurrent `AcquireAsync` get four distinct databases from one template, prepared once; a row written in one is not in another. Disposing a lease drops its database even with an open session. `AcquireAsync(false)` without a dump: `InvalidOperationException`, and the server still serves empty databases. A failed preparation is retried from scratch on the next acquire (prepared twice). Disposing a server never used does not throw. |
| `DedicatedPostgreSQLDatabaseProviderIntegrationTests` | integration | `AcquireAsync(true)` runs the preparation against the container database and returns its connection string. A DAO registered by `AddAsyncDao` queries the leased database (`ExecuteScalarAsync`). `AcquireAsync(false)` without a dump: `InvalidOperationException`. |
| `PostgreSQLFixtureRunnerIntegrationTests` | integration | Through a real DAO, a file inserting a child row before its parent succeeds, and both rows are there afterwards. |

### `Hector.Testing.Fixtures.SqlServer.Tests`

The same classes and behaviours with the SQL Server names, minus the psql meta-command case. In
`SqlServerFixtureRunnerIntegrationTests`, a table trigger that writes an audit row does not fire while the
file runs, and fires again on a later insert (decision 8).

## Solution and packaging

- `src/Directory.Packages.props`: add `Microsoft.AspNetCore.Mvc.Testing` (latest `10.0.x`, matching
  `net10.0`), `Microsoft.Extensions.Caching.Abstractions` (same version as the other `Microsoft.Extensions.*`), `Testcontainers.PostgreSql` and `Testcontainers.MsSql` (`4.17.0`, like `Testcontainers`),
  `xunit.v3.extensibility.core` (same version as `xunit.v3.mtp-v2`).
- `src/Hector.slnx`: a `/Testing/` folder with the four packages; the test projects (with the test web
  app and the provider test suite) under `/Tests/`.
- `CHANGELOG.md`: the four new packages under *Unreleased*.

## Hector's own tests

`Hector.Testing` is the base of Hector's test projects too:

- `src/Hector.Tests.props` adds a project reference to `Hector.Testing`, so every test project gets it.
- The existing `[Trait("Category", "Integration")]` (`Hector.Excel.Tests`, `Hector.Mail.Tests`) become
  `[Trait(TestTraits.Category, TestTraits.Categories.Integration)]`.
- `docs/architecture/testing.md`: integration classes use `TestTraits`, and shared test utilities go in
  `Hector.Testing` instead of being copied across test projects.

## Decisions

1. **Split per provider.** The core knows no provider; each provider package builds its own DAO through
   its `Add<Provider>AsyncDao`. This drops the reflection-based factory and the provider-name string.
   The contract is `AddAsyncDao(services, connectionString)`, not a `CreateAsyncDao` returning an
   instance: the test registrations are the production ones, with nothing for the core to rebuild by
   hand. A DAO outside DI is resolved from a throwaway `ServiceCollection`.
2. **Name `Hector.Testing`.** In line with the other packages.
3. **Singleton DAO, four registrations replaced.** `Add<Provider>AsyncDao` registers `IAsyncDao` as a
   singleton, so Hector applications have singletons that depend on it; a scoped replacement would fail
   `ValidateScopes`. Replacing `AsyncDaoOptions`, `IAsyncDaoHelper` and `IDbConnectionFactory` as well keeps
   every Hector.Data service on the test database. `Schema` and `IgnoreEscape` come from the test
   provider options, not from the application's `AsyncDaoOptions`: the application usually binds them
   from configuration at resolve time, and may not register them at all.
4. **No provider-option constructors on the fixtures; ownership declared by the provider.** The core
   cannot reference the providers, so a fixture takes any `ITestDatabaseProvider`. There is no
   `ownsDatabaseProvider` flag to forget (a forgotten flag leaks the container until Ryuk reaps it at the
   end of the run): a provider implementing `IFixtureOwnedDatabaseProvider` is disposed with the fixture,
   any other is not. Disposing every `IAsyncDisposable` provider was rejected: it would dispose a shared
   server while other classes still use it.
5. **`TestContext` loses `TenantId` and `DatabaseProvider`.** The tenant is an application concern (it goes
   in `Configuration` or in the application fixture); the provider is now the `ITestDatabaseProvider`.
   `TestContext` stays `sealed`, with no item bag: application state (tenant, current user, fake clock)
   lives in the application's derived fixture, which every application already has, or in
   `Configuration` when it is a configuration value.
   `BaseWebApiFixture` loses `enableLogging`: the host already registers logging, so the flag did nothing.
6. **`TestTraits` stays, without a `Unit` category.** `Hector.Testing` is the base for test libraries, so
   the trait constants belong there, with the other shared test utilities. No `Unit` category:
   testing.md says unit tests carry no trait, because traits are multi-valued and an assembly-wide `Unit`
   trait would also match integration classes.
   Because it is the base for every test library, `Hector.Testing` stays light: the database fixtures
   (which bring `Hector.Data`, ASP.NET Core and `Mvc.Testing`) are a separate package,
   `Hector.Testing.Fixtures`, on which the provider packages depend.
7. **A test web app for `BaseWebApiFixture`.** `WebApplicationFactory<TProgram>` needs an entry point that
   builds a host, and the test project's entry point is the test runner. A minimal, non-packable
   `src/Hector.Testing.Fixtures.Tests.WebApp` (one endpoint resolving `IAsyncDao`, one hosted service) is
   the `TProgram`; only `Hector.Testing.Fixtures.Tests` references it. Its `Program` uses minimal hosting
   (`WebApplication.CreateBuilder`), so the factory goes through the deferred host path of real
   applications, where late host configuration and content root changes can fail. A `TestProgram` inside
   the test project with an overridden `CreateHostBuilder()` was rejected: simpler, but it bypasses that
   path.
8. **SQL Server fixture files suspend triggers too.** PostgreSQL's `replica` role suspends triggers as
   well as foreign keys; SQL Server's `NOCHECK CONSTRAINT` only suspends constraints. The SQL Server runner
   also disables every table's triggers, so a fixture file behaves the same on both providers: a trigger
   firing during a seed (audit rows, computed columns, cascades) would add rows or fail on SQL Server only,
   and a fixture file that relies on a trigger is fragile anyway.
9. **A shared test suite for the providers.** The provider behaviours live once, in abstract classes in
   a non-packable `src/Hector.Testing.Fixtures.Tests.Shared`, referenced by each provider test project. With
   `Hector.Testing.Fixtures.Oracle` in view, duplication would triple; a new provider inherits the suite. Rejected:
   duplicating the tests per project, and shipping the bases in `Hector.Testing.Fixtures` as a public
   conformance suite (test code with `[Fact]` inside a distributed package). Like the test web app, it is
   a test asset, an accepted exception to "a test project references only its library".
10. **Dump restore is tested with a dump made at test time.** Restoring a real backup (typically from
    production) is the point of the harness, so it is tested. No binary asset in the repository (tied to
    the server version, to regenerate on every image change): each container has an `internal
    BackupDatabaseAsync`, visible to its test project only. It stays internal because it has no real
    consumer use: starting backups are made once, outside the tests, with the standard tools; fixtures are
    sped up by the shared server's templates; a failing test's database is inspected through `DebugPort`.
    Making it public later breaks nothing.
11. **Dumps are never loaded into memory.** The ported code reads the whole dump into a `byte[]` and copies
    that: a production backup of a few GB takes that much memory in the test process, and one over ~2 GB
    cannot be restored at all. Verified on Testcontainers 4.17.0: its `CopyAsync` overload taking a
    `FileInfo` builds the archive in memory too and fails over 2 GB. So the folder of the dump is mounted
    read-only (`WithBindMount`): the providers set `DumpFolder` from `DumpFilePath`. The file is then copied
    to the container's own disk before the restore: `pg_restore` seeks through it, and a 2.3 GB dump took
    212 s from a mounted folder on Docker Desktop for Windows against 41 s with the copy. A dump outside
    `DumpFolder` is copied through Testcontainers, up to 2 GB. Accepted: mounting needs a Docker daemon that
    sees the host paths.
12. **PostgreSQL clones use `STRATEGY = FILE_COPY`.** The default `WAL_LOG` (PostgreSQL 15+) copies the
    template block by block through the WAL and suits small templates; with a template restored from a
    production dump, every acquire would write the whole database twice. `FILE_COPY` copies the files and
    forces a checkpoint, which is cheap in this container (`fsync=off`). Measured on a 1.3 GB database: 0.4–1.2 s
    with `FILE_COPY` against about 2.5 s with `WAL_LOG`.
