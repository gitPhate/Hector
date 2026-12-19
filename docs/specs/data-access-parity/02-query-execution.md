# 02. Query execution

Priority: **P1** (2.1 to 2.5), **P2** (2.6, 2.7)

## Problem

`ExecuteSelectQueryAsync<T>` always loads the full result in memory. There is no way to process
large results row by row, to call stored procedures with output parameters, to run multi-statement
scripts, or to read sequences.

Kyklos reference: `CreateAsyncEnumerableFromQuery`, `ExecuteActionOnReaderAsync`,
`ExecuteStoredProcedureAsync`, `ExecuteScriptAsync`, `ExecuteCommandsAsync`,
`GetNextValueForSequenceAsync`, `GetRangeValuesForSequenceAsync`, `FillDataTableAsync`,
`Dynamic/DataReaderToDictionaryMapper`.

## Requirements

### 2.1 Streaming query results

```csharp
IAsyncEnumerable<T> StreamSelectQueryAsync<T>(string query, SqlParameter[]? parameters = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
IAsyncEnumerable<T> StreamSelectQueryAsync<T>(IQueryBuilder queryBuilder, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
IAsyncEnumerable<object> StreamSelectQueryAsync(Type type, string query, SqlParameter[]? parameters = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- Uses the same mappers as `ExecuteSelectQueryAsync<T>` (`DataRecordMapperFactory`).
- The connection is opened on the first `MoveNextAsync` and closed when the enumeration ends,
  is disposed early (`break`), or throws.
- `[EnumeratorCancellation]` on the token, so `WithCancellation` works.
- `ExecuteSelectQueryAsync<T>` should be reimplemented on top of the stream to keep one code path.
- Inside an `ITransactionalAsyncDao` the stream uses the ambient connection and does not close it.

### 2.2 Callback on reader

```csharp
Task ExecuteActionOnReaderAsync(Func<int, DbDataReader, Task<bool>> action, string query, SqlParameter[]? parameters = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- `action` receives the 0-based row index and the reader positioned on the row.
- Returning `false` stops reading and closes the reader.
- Useful when the caller needs raw column access (dynamic columns, binary streaming).

### 2.3 Stored procedures

```csharp
Task<Dictionary<string, object?>> ExecuteStoredProcedureAsync(string procedureName, SqlParameter[]? parameters = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- `CommandType.StoredProcedure`. The procedure name is qualified with the schema unless already qualified.
- `SqlParameter` needs a `Direction` (`Input`, `Output`, `InputOutput`, `ReturnValue`) and, for output
  parameters, `Size`. This is a change to the existing `SqlParameter` class.
- The result maps every non-input parameter name to its value after execution (`DBNull` becomes `null`).
- Oracle: procedures returning `REF CURSOR` are out of scope for this item; use 2.2 with a raw
  `DbParameter` in the meantime.

### 2.4 Scripts and command batches

```csharp
Task<int[]> ExecuteCommandsAsync(AsyncDaoCommand[] commands, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
Task ExecuteScriptAsync(string script, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- `ExecuteCommandsAsync` runs the commands in order on one connection and one transaction, and
  returns the affected rows of each one.
- `ExecuteScriptAsync` runs a multi-statement script. Providers that cannot run several statements
  in one command (`SupportsScripts == false`, see 08) split it: SqlServer on `GO` lines, Oracle on
  `/` lines and wraps when needed in an anonymous `BEGIN ... END;` block. The splitting rule belongs
  to the provider helper.

### 2.5 Sequences

```csharp
Task<long> GetNextValueForSequenceAsync(string sequenceName, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
Task<long[]> GetRangeValuesForSequenceAsync(string sequenceName, int rangeSize, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- SqlServer: `NEXT VALUE FOR` / `sp_sequence_get_range`. Oracle: `<seq>.NEXTVAL` from `DUAL`, `CONNECT BY LEVEL <= n` for ranges.
- The range must be contiguous only if the provider guarantees it; the contract returns `rangeSize`
  distinct, increasing values.
- `IAsyncDaoHelper.SequenceValue` stays for use inside SQL text.

### 2.6 Dynamic results (P2)

```csharp
Task<Dictionary<string, object?>[]> ExecuteSelectQueryAsDictionariesAsync(string query, SqlParameter[]? parameters = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- One dictionary per row, keys are column names (case-insensitive comparer), `DBNull` becomes `null`.
- For queries whose shape is not known at compile time (reporting, admin tools).
- Kyklos also builds runtime types (`DynamicDbItemTypeFactory`); not required here, see 09.

### 2.7 DataTable (P2, to be confirmed)

```csharp
Task<DataTable> GetDataTableAsync(string query, SqlParameter[]? parameters = null, string tableName = "Table", int timeoutInSeconds = 30, CancellationToken cancellationToken = default);
```

- Only if a consumer needs it (grids, Excel export). Kyklos ships a whole async `DbDataAdapter`
  port for this; Hector should use `DataTable.Load(reader)` instead.

## Acceptance criteria

- Streaming 1,000,000 rows keeps memory flat (no full materialisation) in an integration test or benchmark.
- Breaking out of an `await foreach` closes the connection (verified with a connection counter or pool stats).
- A stored procedure with one input and one output parameter returns the output value on both providers.
- `GetRangeValuesForSequenceAsync(seq, 100)` returns 100 distinct increasing values.
- `ExecuteCommandsAsync` rolls back all commands when one fails.

## Open questions

1. Rename the existing `ExecuteSelectQueryAsync` family for symmetry (`QueryAsync` / `StreamAsync`)
   or keep names and add `Stream...`?
2. Is `DataTable` support needed by any current consumer?
