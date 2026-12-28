# 01. Hector.Data

Code: `src/Hector.Data`. Tests: `src/Hector.Data.Tests` (does not exist yet). Unit tests only: the behaviours that
need a database are in the shared suite of [part 2](02-sqlserver-postgresql.md). The contract is in the
[README](README.md).

## Infrastructure

- `Hector.Testing`: `TestTraits.Categories.KnownBug = "KnownBug"`.
- `docs/architecture/testing.md`:
  - the `KnownBug` category and the rules of *Red tests*, the `Skip` exception included;
  - the default suite becomes
    `dotnet test --filter-not-trait "Category=Integration" --filter-not-trait "Category=KnownBug"`; the known bugs
    run with `--filter-trait "Category=KnownBug"`;
  - provider test projects may reference their fixture package and a shared suite.
- `src/Hector.Data.Tests`: imports `Hector.Tests.props`, references only `Hector.Data`, added to `Hector.slnx` under
  `/Testing/Data/`.
- `Hector.Data.csproj`: `InternalsVisibleTo` for `Hector.Data.Tests`, as in `Hector.Excel` and `Hector.Threading`.

## Behaviours

| Class under test | Behaviours |
|---|---|
| `GenericDataRecordMapper<T>`, over the reader of an in-memory `DataTable` | Single value, entity, tuple, tuple mixing single values and entities. Columns not in the entity are ignored. Conversion between numeric types. The `NULL` and case rows of *Queries and parameters*. A dictionary type: `NotSupportedException`. A type that is not an `IBaseEntity`: `NotSupportedException`. |
| `EnumerableDbDataReader<T>`, `ArrayDbDataReader<T>` | Reads every item in order, then `Read` returns `false`. Empty source. Values by ordinal and by name. `GetValues` with an array shorter than the fields. `GetBytes` and `GetChars` from an offset. The reader rows of *Readers, entities and type mapping*. |
| `EntityDbDataReader<T>` | Fields in `ColumnOrder`. `GetOrdinal` by column name and by property name. `GetSchemaTable`: name, ordinal, type, nullability, key, size, precision and scale of each column. |
| `EntityPropertyInfoAttribute` | The argument order row. `MaxLength` on a non-string type, `NumericPrecision` and `NumericScale` on a non-numeric type: `NotSupportedException`. |
| `EntityHelper`, `EntityDefinition` | Only properties with the attribute; `ColumnName` falls back to the property name; key fields in `ColumnOrder`. Table name; missing attribute with `throwIfNotFound: false` returns an empty string. A type that is not an `IBaseEntity`: `NotSupportedException`. Entity types of an assembly: abstract types and types without `EntityInfo` left out, predicate applied. |
| `DbConnectionContext`, with a substituted `IDbConnectionFactory` | The failure rows of *Transactions*: rollback, commit and `CloseAsync`, with the resulting `TransactionStatus`. `Dispose` with an open transaction rolls back. A child context shares connection and transaction and never commits, rolls back or closes them. `DbConnection` before opening: an exception. |
| `BaseAsyncDao`, through a minimal test DAO | A factory whose `OpenAsync` throws: `ExecuteNonQueryAsync` and `ExecuteInTransactionAsync` propagate that exception. `Schema`: `"dbo"` gives `"dbo."`, a blank one gives an empty string. |
| `BaseAsyncDaoHelper`, through a minimal test helper | `EscapeValue`: plain, already escaped, blank, with `ignoreEscape`. `BuildParameterName` by name and by index. `MapTypeToDbType`: each supported type, `byte` included; an unsupported type: `NotSupportedException`. |
| `AsyncDaoFactory` | Unknown provider: `TypeLoadException`. The known ones are in the provider projects. |

`IBaseEntity`, `EntityInfoAttribute` and the option records get no tests: they only hold values.

## Acceptance criteria

- The project, the trait and the `testing.md` changes exist as described.
- Every behaviour above has a test. Each red one carries the trait and an open card.
- The default suite is green. `--filter-trait "Category=KnownBug"` runs only tests that fail.
