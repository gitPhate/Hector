# 03. Transactions

Priority: **P1**

## Problem

In Hector the transaction behaviour is fixed by the method:

- `ExecuteNonQueryAsync` always opens its own transaction (on a plain dao);
- `ExecuteSelectQueryAsync` and `ExecuteScalarAsync` never open one;
- inside `ExecuteInTransactionAsync` everything joins the outer transaction.

The caller cannot:

- run a command **without** a transaction (needed for some DDL, for `TRUNCATE`, for long batch
  jobs that commit per chunk);
- force a **new, independent** transaction from inside a transactional dao (audit or log rows that
  must survive a rollback of the business transaction);
- choose the isolation level of a single command;
- react to an error inside `ExecuteInTransactionAsync` before the rollback;
- inspect the state of the current transaction.

Kyklos reference: `KTransactionOptions`, `KTransactionMode`, `KConnTxContext`,
`TransactionalAsyncDaoExtensions`, `IAsyncDao.DoInTransactionAsync`.

## Requirements

### 3.1 Transaction mode

```csharp
public enum DaoTransactionMode
{
    UseExisting,    // join the ambient transaction; start one if none exists (default for writes)
    RequiresNew,    // always open a new connection and transaction
    NoTransaction   // run in auto-commit on its own connection, ignore any ambient transaction
}

public record DaoTransactionOptions(DaoTransactionMode Mode = DaoTransactionMode.UseExisting, IsolationLevel IsolationLevel = IsolationLevel.ReadCommitted)
{
    public static DaoTransactionOptions Default { get; } = new();
    public static DaoTransactionOptions NoTransaction { get; } = new(DaoTransactionMode.NoTransaction);
    public static DaoTransactionOptions RequiresNew { get; } = new(DaoTransactionMode.RequiresNew);
}
```

Behaviour matrix:

| Mode | Plain dao | Transactional dao |
|---|---|---|
| `UseExisting` | new connection + transaction, committed at the end of the call | joins the ambient transaction |
| `RequiresNew` | new connection + transaction | new connection + transaction, independent of the ambient one |
| `NoTransaction` | new connection, auto-commit | new connection, auto-commit |

- Read methods (`ExecuteSelectQueryAsync`, `ExecuteScalarAsync`, streams) on a plain dao keep
  opening no transaction when the mode is `UseExisting`; the isolation level only applies when
  a transaction is opened. See open question 2.
- `RequiresNew` and `NoTransaction` inside a transactional dao need a provider that supports a
  second concurrent connection (`SupportsConcurrentConnections`, see 08); if not, throw
  `NotSupportedException` rather than deadlock.

### 3.2 Where the options go

Proposal (see open question 1): an optional `DaoTransactionOptions? transactionOptions = null`
parameter on every method that runs SQL, placed before `cancellationToken`. `null` means
`DaoTransactionOptions.Default`.

### 3.3 `ExecuteInTransactionAsync` extensions

```csharp
Task ExecuteInTransactionAsync(Func<ITransactionalAsyncDao, Task> action, Func<Exception, Task>? onError = null, DaoTransactionOptions? transactionOptions = null, CancellationToken cancellationToken = default);
Task<TResult> ExecuteInTransactionAsync<TResult>(Func<ITransactionalAsyncDao, Task<TResult>> action, Func<Exception, Task>? onError = null, DaoTransactionOptions? transactionOptions = null, CancellationToken cancellationToken = default);
```

- `onError` runs after the rollback and before the exception is rethrown. An exception thrown by
  `onError` is wrapped in an `AggregateException` with the original one.
- The generic overload returns a value from the transactional block.
- Nested call on an `ITransactionalAsyncDao` with `UseExisting` joins the outer transaction
  (current behaviour of `DbConnectionContext` with a parent); with `RequiresNew` it opens an
  independent one.
- If an inner block fails and the exception is swallowed by the caller, the outer transaction is
  marked aborted: any later commit attempt throws `TransactionAbortedException` instead of
  committing a half-done unit of work.

### 3.4 Transaction state

```csharp
public interface ITransactionalAsyncDao : IAsyncDao
{
    DbConnectionContext ConnectionContext { get; }
    TransactionStatus TransactionStatus { get; }   // NotStarted, InProgress, Committed, RolledBack, Aborted
    int NestingLevel { get; }
}
```

- Adds `Aborted` to the existing `TransactionStatus` enum.

### 3.5 Bulk copy and transactions

- `ExecuteBulkCopyAsync` honours `DaoTransactionOptions`: with `UseExisting` it passes the ambient
  transaction to the provider bulk API (SqlServer `SqlBulkCopy(connection, options, transaction)`),
  with `NoTransaction` it uses the provider internal transaction per batch.
- Equivalent of Kyklos `BulkCopyTransactionMode`; no separate enum needed.

### 3.6 Hook on connection open (P2)

- `AsyncDaoOptions` gains `Func<DbConnection, DbTransaction?, CancellationToken, Task>? OnConnectionOpened`.
- Used for session setup (`ALTER SESSION SET NLS_...` on Oracle, `SET ARITHABORT ON` on SqlServer,
  setting a context user for audit triggers).

## Acceptance criteria

- A write with `RequiresNew` inside `ExecuteInTransactionAsync` is persisted even when the outer
  block throws.
- A write with `NoTransaction` is visible to another connection before the call returns.
- `onError` is called exactly once, after rollback, with the original exception.
- A nested failure that the caller catches leaves the outer transaction `Aborted` and its commit throws.
- Existing tests keep passing with default options (no behaviour change when options are omitted).

## Open questions

1. Parameter on every method (Kyklos style, very verbose signatures) or a scoped dao
   (`dao.WithTransaction(DaoTransactionOptions.RequiresNew).InsertEntityAsync(...)`)? The second
   keeps signatures short and fits Hector's existing `ITransactionalAsyncDao` pattern.
2. Should reads on a plain dao open a transaction when the caller sets an isolation level
   (e.g. `Snapshot`/`Serializable` reads)?
3. Kyklos has `rollbackOnError` on every method (default `true`). Is there a real use for `false`?
   This spec drops it unless a consumer needs it.
