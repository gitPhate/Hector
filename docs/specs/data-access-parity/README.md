# Hector.Data: feature parity with Kyklos.BCL.Data

## Purpose

`Hector.Data` is the data access layer of Hector. It is meant to replace `Kyklos.BCL.Data`
(`Kyklos-Essentials/src/libs/BCL/Kyklos.BCL.Data`) for new code. Today Hector covers only a
small part of the tools Kyklos offers. This spec lists the missing capabilities and defines,
for each one, the expected API, behaviour and acceptance criteria.

The spec compares **tools** (what a consumer can do), not implementations. Kyklos code is a
reference for behaviour, not a template to port line by line.

## Scope

In scope: the provider-agnostic core (`Hector.Data`) and the contracts that every provider
(`Hector.Data.SqlServer`, `Hector.Data.Oracle`, future ones) must fulfil.

Out of scope:

- The query builder (`IQueryBuilder`, conditions from expressions, joins, `ExtendedQueryBuilder`,
  `IUpdateTableBuilder`, `SqlExp`). It gets its own spec. Features below that depend on it are
  marked **[QB]** and are deferred until that spec exists.
- Provider-specific implementations (MySQL, PostgreSQL, SQLite, DB2/AS400, MariaDB).
- The non-DAO utilities of Kyklos: `DataTable`/`DataSet` extensions, pivoting, console
  printing, `KLightDataSet`, lookups, CSV/Excel/XML helpers, `SerialWriter` (Akka actor).
  See [09-not-ported.md](09-not-ported.md).

## Current state of Hector.Data

| Area | Available today |
|---|---|
| Execution | `ExecuteScalarAsync<T>`, `ExecuteNonQueryAsync`, `ExecuteSelectQueryAsync<T>` (materialised `T[]`) |
| Mapping | entity, tuple, single value, generic mappers (`DataMapping/`) |
| Bulk | `ExecuteBulkCopyAsync<T>`, `ExecuteUpsertAsync<T>` (provider-specific) |
| Transactions | `ExecuteInTransactionAsync`, `ITransactionalAsyncDao`, nested `DbConnectionContext` |
| Entities | `IBaseEntity`, `EntityInfoAttribute`, `EntityPropertyInfoAttribute`, `EntityDefinition`, `EntityHelper` |
| Provider helper | `IAsyncDaoHelper`: escaping, SQL function names, parameter naming, type mapping |
| Wiring | reflection-based `AsyncDaoFactory`, one `Add<Provider>AsyncDao` DI extension per provider |
| Readers | `EnumerableDbDataReader<T>`, `EntityDbDataReader<T>`, `ArrayDbDataReader<T>` |

## Documents

| # | Document | Content | Priority |
|---|---|---|---|
| 01 | [Entity CRUD](01-entity-crud.md) | single-entity insert/update/delete/upsert, exists, get by key, count, paging, delete by keys | P1 |
| 02 | [Query execution](02-query-execution.md) | streaming, reader callbacks, stored procedures, scripts, sequences, dynamic results | P1 |
| 03 | [Transactions](03-transactions.md) | per-call transaction mode, error callback, state inspection | P1 |
| 04 | [Errors](04-errors.md) | provider error classification, typed exceptions | P1 |
| 05 | [Cross-cutting](05-cross-cutting.md) | logging, decorators, null dao, cloning, DI configuration, password masking | P1/P2 |
| 06 | [Entity model](06-entity-model.md) | row version, read-only, default values, indexes, unique, FK, views, audit, base entities | P1/P2 |
| 07 | [Metadata and DDL](07-metadata-ddl.md) | schema introspection, DDL generation, staging, table copy/move | P2/P3 |
| 08 | [Provider helper](08-provider-helper.md) | capability flags, limits, name escaping, fast IN | P2 |
| 09 | [Not ported](09-not-ported.md) | Kyklos tools deliberately left out, and why | — |

Priorities:

- **P1**: needed by almost every consumer. Do first.
- **P2**: needed by specific consumers (schema management, multi-provider apps).
- **P3**: niche; implement on demand.

## Suggested delivery order

1. 04 Errors (small, unlocks retry logic and typed exceptions used everywhere else).
2. 03 Transactions (the transaction-mode parameter changes every signature: settle it before adding methods).
3. 06 Entity model, P1 part (row version, read-only): CRUD depends on it.
4. 01 Entity CRUD.
5. 02 Query execution.
6. 05 Cross-cutting.
7. 08 Provider helper, 06 P2 part, 07 Metadata and DDL.

## Conventions for all new API

These keep new members consistent with what `Hector.Data` already exposes.

- Async only. Every I/O method ends in `Async`, takes `CancellationToken cancellationToken = default`
  as the last parameter and uses `ConfigureAwait(false)`.
- Parameters are `SqlParameter[]? parameters = null` (Hector's type), not `IDataParameterCollection`.
- Timeouts are `int timeoutInSeconds = 30`, as in the current API.
- Entity methods are generic with `where T : IBaseEntity`. Kyklos takes `object item`; Hector does not.
- Collections returned materialised are arrays (`T[]`), not `IReadOnlyList<T>`.
- Optional table name and schema overrides: `string? tableName = null`. Schema comes from
  `AsyncDaoOptions.Schema` unless overridden.
- New methods go on `IAsyncDao` when a provider may need to override them, otherwise as
  extension methods in `AsyncDaoExtensions`.
- Every method that runs SQL works both on a plain `IAsyncDao` and on an `ITransactionalAsyncDao`
  (in the latter case it joins the existing transaction, see 03).

## Target framework constraints

`Hector.Data` targets `netstandard2.0` and `netstandard2.1`.

- `IAsyncEnumerable<T>` on `netstandard2.0` needs `Microsoft.Bcl.AsyncInterfaces`.
- `DbConnection.BeginTransactionAsync`, `DbTransaction.CommitAsync` etc. exist only on 2.1;
  keep the existing `#if NETSTANDARD2_1_OR_GREATER` pattern.
- Logging needs `Microsoft.Extensions.Logging.Abstractions` (see 05).

## Open questions (cross-document)

1. Should the transaction mode be a parameter on every method (Kyklos style) or a property of the
   dao instance (`dao.WithTransactionMode(...)`)? See [03](03-transactions.md#open-questions).
2. Does `ExecuteScalarAsync<T>` keep returning `T?` or switch to an option type to tell
   "no row" from "NULL value"? Kyklos returns `Option<T>`.
3. Is `DataTable` support (`FillDataTableAsync`) wanted at all in Hector? See [02](02-query-execution.md).
