# 04. Errors

Priority: **P1**

## Problem

Hector lets provider exceptions (`SqlException`, `OracleException`) reach the caller as they are.
The caller must know the provider and its error codes to tell a duplicate key from a deadlock,
so retry logic and user-facing messages are provider-specific.

Kyklos reference: `IDbProviderHelper.ErrorIs*`, `DbProviderHelperExtMethods`, `Exceptions/*`.

## Requirements

### 4.1 Error classification

```csharp
public enum DbErrorKind
{
    Unknown,
    BadSqlGrammar,
    InvalidResultSetAccess,
    DataAccessResourceFailure,
    TransientResourceFailure,
    PermissionDenied,
    DataIntegrityViolation,
    DuplicateKey,
    ForeignKeyViolation,
    NotNullViolation,
    CannotAcquireLock,
    DeadlockLoser,
    CannotSerializeTransaction,
    ObjectAlreadyExists,
    ObjectNotFound,
    Timeout
}

public interface IAsyncDaoHelper
{
    // existing members ...
    DbErrorKind ClassifyError(Exception error);
}
```

Plus extension helpers for readability:

```csharp
public static bool IsDuplicateKey(this IAsyncDao dao, Exception error);
public static bool IsDeadlock(this IAsyncDao dao, Exception error);
public static bool IsTransient(this IAsyncDao dao, Exception error);  // TransientResourceFailure, DeadlockLoser, CannotAcquireLock, CannotSerializeTransaction, Timeout
```

- `ClassifyError` unwraps `AggregateException` and inner exceptions until it finds a provider exception.
- Each provider maps its codes. Minimum set:

| Kind | SqlServer | Oracle |
|---|---|---|
| DuplicateKey | 2601, 2627 | ORA-00001 |
| ForeignKeyViolation | 547 | ORA-02291, ORA-02292 |
| NotNullViolation | 515 | ORA-01400 |
| DeadlockLoser | 1205 | ORA-00060 |
| CannotAcquireLock | 1222 | ORA-00054, ORA-30006 |
| CannotSerializeTransaction | 3960 | ORA-08177 |
| BadSqlGrammar | 102, 156, 207, 208 | ORA-00900..ORA-00999 range used by Kyklos |
| ObjectAlreadyExists | 2714 | ORA-00955 |
| ObjectNotFound | 208 (invalid object name) | ORA-00942 |
| PermissionDenied | 229, 230 | ORA-01031 |
| Timeout | -2 | ORA-01013 |

The exact list is checked against the Kyklos provider helpers during implementation.

### 4.2 Typed exceptions (opt-in)

```csharp
public class DaoException : DbException { public DbErrorKind Kind { get; } public string? CommandText { get; } }
public class DuplicateKeyException : DaoException { }
public class ForeignKeyViolationException : DaoException { }
public class DeadlockException : DaoException { }
public class NoPrimaryKeyDefinedException : InvalidOperationException { public Type EntityType { get; } }
```

- `AsyncDaoOptions.TranslateExceptions` (default `false` to keep the current behaviour) wraps
  provider exceptions in `DaoException` subclasses, keeping the original as `InnerException`.
- `CommandText` is set only when the logging settings allow SQL text in errors (see 05).
- Non-provider exceptions (`DBConcurrencyException`, `ArgumentException`, cancellation) are never wrapped.

### 4.3 Validation exceptions for entities (P2)

- `MaxLengthExceededException` and `NotNullConstraintException`, thrown by the optional entity
  validation described in 06 before sending data to the server.

## Acceptance criteria

- On both providers, an integration test provokes duplicate key, FK violation, not-null violation,
  missing table and syntax error, and `ClassifyError` returns the right kind.
- With `TranslateExceptions = true`, a duplicate key insert throws `DuplicateKeyException` whose
  `InnerException` is the provider exception.
- With the default options the thrown exception type is unchanged.

## Open questions

1. Should translation be on by default in a future major version?
2. Is a built-in retry helper (`dao.RetryOnTransientAsync(...)`) in scope, or left to Polly?
