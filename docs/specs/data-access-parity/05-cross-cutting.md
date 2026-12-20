# 05. Cross-cutting concerns

Priority: **P1** (5.1, 5.2, 5.5), **P2** (5.3, 5.4, 5.6)

## Problem

Hector has no logging of executed SQL, no way to wrap a dao with extra behaviour, no test double,
and its DI registration is one method per provider with no configuration binding.

Kyklos reference: `Kyklos.Kernel.Data.Async.Logging` (`AsyncDaoWithLogger`, `SqlLoggingSettings`),
`IAsyncDaoDecorator`, `NullAsyncDao`, `CloneDao`, `DaoIdentifier`,
`Kyklos.Kernel.Data.Async.Microsoft.DependencyInjection` (`AsyncDaoConfigurationBuilder`),
`ObscurePasswordInConnectionString`, `ReplaceParametersInSqlStringForImmediateExecute`.

## Requirements

### 5.1 SQL logging

- New package `Hector.Data.Logging` (keeps `Microsoft.Extensions.Logging` out of the core),
  or an optional `ILogger?` in `AsyncDaoOptions` if we accept the dependency in the core. See open question 1.

```csharp
public class SqlLoggingSettings
{
    public bool Enabled { get; set; } = true;
    public LogLevel LogLevel { get; set; } = LogLevel.Debug;
    public bool LogParameterValues { get; set; } = false;   // values can contain personal data
    public bool InlineParameters { get; set; } = false;     // render SQL with values substituted, for copy-paste
    public int? MaxLoggedLength { get; set; } = 4000;
    public int? MaxStackFrames { get; set; } = null;        // null = no stack trace
}

public static IAsyncDao WithLogging(this IAsyncDao dao, ILogger logger, SqlLoggingSettings? settings = null);
```

Each executed command logs: dao identifier, command text, parameters (per settings), elapsed time,
affected rows or row count, and on failure the exception with `DbErrorKind` (see 04).
Use `LoggerMessage`-style structured fields (`{DaoId}`, `{ElapsedMs}`, `{Sql}`) so logs are queryable.

`InlineParameters` needs a helper on the provider:

```csharp
string IAsyncDaoHelper.FormatLiteral(object? value, Type type);   // 'O''Brien', TO_DATE(...), 0x..., NULL
string RenderSqlWithParameters(string sql, SqlParameter[]? parameters, int? maxLength);
```

The rendered SQL is for logs only, never executed.

### 5.2 Decorator support

```csharp
public interface IAsyncDaoDecorator : IAsyncDao
{
    IAsyncDao Inner { get; }
}

public static IAsyncDao Unwrap(this IAsyncDao dao);                   // innermost dao
public static bool IsDaoOfType<T>(this IAsyncDao dao) where T : IAsyncDao;   // looks through decorators
```

- A base class `AsyncDaoDecoratorBase` forwards every member to `Inner`, so a decorator overrides
  only what it needs. Logging (5.1) is the first decorator.
- `ExecuteInTransactionAsync` on a decorator must hand a **decorated** transactional dao to the
  callback, otherwise logging is lost inside transactions. The base class handles this.

### 5.3 Null dao (P2)

- `NullAsyncDao`: every write returns 0, every read returns empty, scalar returns `default`,
  transactions run the callback with a null transactional dao. For unit tests and dry runs.

### 5.4 Identity and cloning (P2)

- `string DaoIdentifier { get; }` on `IAsyncDao`: provider name + server + database (+ schema),
  never the password. Used in logs and in caches keyed by database.
- Kyklos `CloneDao()` exists because its dao carries mutable state. Hector's dao is stateless
  after construction, so cloning is **not** required; document it instead.

### 5.5 DI configuration

```csharp
services.AddAsyncDao(builder => builder
    .UseSqlServer()                                   // or .UseOracle(), .UseProvider("Oracle")
    .WithConnectionString(configuration.GetConnectionString("Main"))
    .WithSchema("dbo")
    .WithIgnoreEscape(false)
    .WithLogging(settings => settings.LogParameterValues = false));

services.AddAsyncDao(configuration.GetSection("Database"));   // binds ProviderName, ConnectionString, Schema, IgnoreEscape, Logging
services.AddAsyncDao<TMarker>(...);                           // named/typed registration when an app talks to more than one database
```

- Lives in `Hector.Data` DI extensions (or `Hector.DependencyInjection`), provider-agnostic.
- `UseSqlServer()` / `UseOracle()` live in the provider packages as extensions on the builder,
  replacing today's `AddSqlServerAsyncDao` (kept as obsolete wrappers).
- Throws `InvalidOperationException` at registration when both a configuration section and explicit
  values set the same option with different values (Kyklos `AmbiguousConfigurationDataProvidedException`).
- Typed registration resolves `IAsyncDao<TMarker>` for multi-database apps.

### 5.6 Connection string helpers (P2)

```csharp
string IAsyncDaoHelper.MaskPassword(string connectionString);     // Password=***
DbConnectionStringBuilder IAsyncDaoHelper.CreateConnectionStringBuilder(string connectionString);
```

- Every log line and exception message that mentions a connection string uses the masked form.

## Acceptance criteria

- With logging enabled, a failed insert logs one entry with SQL, elapsed time, error kind, and no
  parameter values when `LogParameterValues = false`.
- Operations inside `ExecuteInTransactionAsync` on a logged dao are logged.
- `Unwrap()` on a logged dao returns the provider dao.
- An app can register two daos (SqlServer and Oracle) and resolve each by marker type.
- No connection string with a clear password appears in any log or exception message.

## Open questions

1. Accept `Microsoft.Extensions.Logging.Abstractions` as a dependency of `Hector.Data`, or keep it in
   a separate `Hector.Data.Logging` package?
2. DI extensions in `Hector.Data` itself or in `Hector.DependencyInjection`?
