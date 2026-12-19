# 01. Entity CRUD

Priority: **P1**

## Problem

Hector can only write entities in bulk (`ExecuteBulkCopyAsync`, `ExecuteUpsertAsync`) and read
them through hand-written SQL. A consumer that wants to insert, update or delete one row, or read
a row by primary key, has to write the SQL by hand, even though `EntityDefinition` already knows
the table, the columns and the primary key.

Kyklos reference: `IAsyncDao.InsertEntityAsync`, `UpdateEntityAsync`, `DeleteEntityAsync`,
`EntityExistsAsync`, `FastDeleteEntitiesByIdsAsync`, `AsyncDaoExtMethods.UpsertEntityAsync`,
`GetItemsAsync`, `GetAllItemsAsync`, `CountItemsAsync`, `GetPaginatedItemsAsync`.

## Requirements

### 1.1 Insert one entity

```csharp
Task<int> InsertEntityAsync<T>(T item, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- Builds `INSERT INTO <schema><table> (<columns>) VALUES (<params>)` from `EntityDefinition<T>`.
- Columns marked `IsReadOnly` (see 06) are excluded.
- A row-version column (see 06) is inserted with its initial value (`1` if the property is `0`/null).
- Returns the number of affected rows.
- Column and table names are escaped through `IAsyncDaoHelper` unless `IgnoreEscape` is set.

### 1.2 Update one entity by primary key

```csharp
Task<int> UpdateEntityAsync<T>(T item, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- `UPDATE ... SET <non-key, non-read-only columns> WHERE <pk columns> = <pk values>`.
- Throws `NoPrimaryKeyDefinedException` (see 04) if the entity has no primary key.
- **Optimistic concurrency**: when the entity has a row-version column:
  - the `SET` clause adds `<rv> = <rv> + 1`;
  - the `WHERE` clause adds `AND <rv> = @currentRowVersion`;
  - if 0 rows are affected, throws `DBConcurrencyException` with table, key values and row version;
  - on success, the in-memory property is incremented, so the same instance can be updated again.

### 1.3 Delete one entity by primary key

```csharp
Task<int> DeleteEntityAsync<T>(T item, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- `DELETE FROM ... WHERE <pk>`. Row version is **not** checked (same as Kyklos). See open question 1.

### 1.4 Exists

```csharp
Task<bool> EntityExistsAsync<T>(T item, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- Checks a row with the same primary key exists. Must not read the full row (use `SELECT 1` or
  `COUNT`, with the provider dummy table when needed).

### 1.5 Upsert one entity

```csharp
Task<int> UpsertEntityAsync<T>(T item, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- Semantically the same as `ExecuteUpsertAsync` with one item. Providers may implement it with a
  single `MERGE` statement instead of the table-type/XML path used for bulk upserts.

### 1.6 Get by primary key

```csharp
Task<T?> GetEntityByKeyAsync<T>(object[] keyValues, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity, new();
Task<T?> GetEntityByKeyAsync<T>(T keyHolder, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity, new();
```

- `keyValues` order follows `ColumnOrder` of the primary-key properties.
- Throws `ArgumentException` when the number of values differs from the number of key columns.
- Returns `null` when no row matches.

Kyklos has no direct equivalent (it goes through `GetItemByExampleAsync`), but this is the most
common read and does not need the query builder.

### 1.7 Get all / count all

```csharp
Task<T[]> GetAllEntitiesAsync<T>(string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity, new();
IAsyncEnumerable<T> StreamAllEntitiesAsync<T>(string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity, new();
Task<long> CountAllEntitiesAsync<T>(string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- The `SELECT` lists the mapped columns explicitly (no `SELECT *`).

### 1.8 Delete many by primary key

```csharp
Task<int> DeleteEntitiesByKeysAsync<T>(IEnumerable<T> items, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- Single-column key: `DELETE ... WHERE pk IN (...)`, split in chunks of at most
  `MaxElementsForInClause` / `MaxNumberOfParameters` (see 08).
- Composite key: provider strategy (temporary table, table-valued parameter, or `OR` of `AND`s
  chunked by parameter limit).
- Returns the total number of deleted rows.
- Runs in one transaction (all chunks or none), unless the caller asks for no transaction (see 03).

### 1.9 Query-dependent reads [QB]

Deferred to the query builder spec, listed here so they are not forgotten:

- `GetItemsAsync<T>(IQueryBuilder)` / streaming variant.
- `CountItemsAsync(IQueryBuilder)`.
- `GetPaginatedItemsAsync<T>(IQueryBuilder)` returning items plus total count
  (`PaginatedQueryResult<T>` in Kyklos, with `DataPagingInfo { Skip, Take, OrderBy[] }`).
- Query by example (`ExampleEntity<T>`: set some properties, each with an optional operator, and
  get the rows matching them).
- Partial update (`UpdateEntity<T>`: set only some columns, skip nulls) and
  `DeleteByConditionAsync<T>(Expression<Func<T, bool>>)`.

## Acceptance criteria

- For each of SqlServer and Oracle, integration tests cover: insert then get by key; update then
  get by key; delete then exists = false; upsert of a new and of an existing row.
- An update with a stale row version throws `DBConcurrencyException` and leaves the row unchanged.
- Read-only columns are never written by insert, update or upsert.
- All methods join the ambient transaction when called on an `ITransactionalAsyncDao`
  (a rollback of the outer transaction undoes them).
- `DeleteEntitiesByKeysAsync` with more keys than the provider parameter limit deletes all of them.

## Open questions

1. Should `DeleteEntityAsync` check the row version too (Kyklos does not)?
2. `GetEntityByKeyAsync` with `object[]` loses type safety. Is the `T keyHolder` overload enough?
3. Do we need a non-generic (`Type`, `object`) overload for callers that only know the type at runtime
   (Kyklos uses `object` everywhere)?
