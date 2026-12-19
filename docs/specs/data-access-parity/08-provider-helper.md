# 08. Provider helper

Priority: **P2**

## Problem

`IAsyncDaoHelper` exposes SQL function names and type mapping, but nothing about provider limits
and capabilities. Generic code (01.8 delete by keys, 02.4 scripts, 03 concurrent connections,
07 DDL) cannot adapt to the provider without `if (provider == ...)` checks.

This document covers only the members needed by the other documents. SQL function names used
by the query builder (`LPad`, `ToDateTime`, date-part extraction, `Collate`, `Union`, recursive CTE
keyword, ...) belong to the query builder spec.

Kyklos reference: `IDbProviderHelper`.

## Requirements

### 8.1 Identity

```csharp
string ProviderName { get; }   // "SqlServer", "Oracle"; same string used by AsyncDaoFactory
```

### 8.2 Limits

```csharp
int MaxNumberOfParameters { get; }     // SqlServer 2100, Oracle 65535 (practical: lower, see below)
int MaxElementsForInClause { get; }    // Oracle 1000, SqlServer: bounded by parameters
```

- Every generic method that builds parameter lists chunks by `min(MaxElementsForInClause, MaxNumberOfParameters - otherParams)`.

### 8.3 Capabilities

```csharp
bool SupportsConcurrentConnections { get; }   // second connection while a transaction is open (03 RequiresNew/NoTransaction)
bool SupportsScripts { get; }                 // several statements in one command (02.4)
bool SupportsSqlValues { get; }               // VALUES (...), (...) row constructors
bool SupportsIfExistsDdl { get; }             // native IF [NOT] EXISTS in DDL (07.3)
bool TransactionalDdl { get; }                // DDL can be rolled back (SqlServer yes, Oracle no)
bool EmptyStringIsNull { get; }               // Oracle: '' is NULL
```

- `EmptyStringIsNull` matters for upsert and comparisons: generic code must not rely on `''` being stored.

### 8.4 Name handling

```csharp
string EscapeTableName(string tableName);    // handles "schema.table"
string EscapeColumnName(string columnName);
string UnescapeName(string escapedName);
(string? Schema, string Table) SplitTableName(string qualifiedName);
string NormalizeUnquotedName(string name);   // Oracle: upper-case; SqlServer: unchanged
```

- Replaces the single `EscapeValue(string)` of today, which does not distinguish tables from columns
  and does not handle qualified names.
- `IgnoreEscape` keeps its meaning: escaping methods return the name unchanged (except columns with
  `ApplyEscape`, see 06.3).

### 8.5 Literal formatting

```csharp
string FormatLiteral(object? value, Type type);   // for logs (05.1) and DDL defaults (07.3), never for executed DML values
```

### 8.6 Error classification

- `DbErrorKind ClassifyError(Exception error)`: defined in 04.

### 8.7 Fast IN (P3)

- Kyklos: when an `IN` list exceeds `ThresholdForFastInCondition`, the values go into a temporary
  table (`Tbl4FastInFilter`) and the condition becomes a join.
- Hector alternative: SqlServer table-valued parameter or `OPENJSON`, Oracle collection binding /
  `JSON_TABLE`. Exposed as a provider method used by 01.8 and by the query builder:

```csharp
(string SqlFragment, SqlParameter[] Parameters) BuildInFilter(string columnExpression, Type valueType, IEnumerable values);
```

- Detailed design deferred to the query builder spec; 01.8 can start with plain chunking.

## Acceptance criteria

- Unit tests per provider assert every flag and limit value.
- `EscapeTableName("dbo.my table")` → `[dbo].[my table]` (SqlServer), `"DBO"."MY TABLE"`-style per Oracle rules.
- `SplitTableName` handles unqualified, qualified and already-escaped names.
- `DeleteEntitiesByKeysAsync` (01.8) with 5,000 keys works on both providers using these limits.

## Open questions

1. Rename `IAsyncDaoHelper` to `IDbProviderHelper` while it grows, or keep the name?
2. `EscapeValue` is used by the query builder today: deprecate it in favour of 8.4 now, or in the QB spec?
