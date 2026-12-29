# Tests for Hector.Data and its providers

## Purpose

`Hector.Data` has no test project. `Hector.Data.SqlServer` and `Hector.Data.Oracle` have one test each, on the
factory; `Hector.Data.PostgreSQL` has unit tests on its helper and insert builder. No test runs a select, a bulk
copy or an upsert against a database. This spec defines the tests that pin the behaviour of the four libraries,
following [docs/architecture/testing.md](../../architecture/testing.md), and the contract they assert.

**The bugs the tests find are not fixed here.** Each one gets a red test and a card (see *Red tests*).

Vocabulary: **Provider**, **Test Database**, **Template** and **Lease**, as in [GLOSSARY.md](../../../GLOSSARY.md).

## Parts

One pull request per part. Part 2 needs part 1; part 4 needs parts 2 and 3; part 3 can run in parallel.

| # | Document | Content |
|---|---|---|
| 1 | [Hector.Data](01-hector-data.md) | `KnownBug` category, `testing.md` update, new `Hector.Data.Tests` |
| 2 | [SQL Server and PostgreSQL](02-sqlserver-postgresql.md) | `Hector.Data.Tests.Shared`, unit and integration tests of both providers |
| 3 | [Oracle fixtures](03-oracle-fixtures.md) | `Hector.Testing.Fixtures.Oracle` and its tests |
| 4 | [Oracle](04-oracle.md) | unit and integration tests of `Hector.Data.Oracle` |

## Out of scope

- **Query builder**: `IQueryBuilder`, its placeholders, the DAO overloads taking it, and the SQL function templates
  of `IAsyncDaoHelper` (`SubstringFunction`, `TrimFunction`, `ReplaceFunction`, …), which only the query builder
  uses. It will be redesigned. For that work: `ReplaceFunction` on SQL Server and Oracle has two placeholders
  instead of three. The existing PostgreSQL tests on these members stay as they are.
- **A nested block that fails while the caller swallows the exception**: the outer transaction still commits. The
  `Aborted` status of [03-transactions.md](../data-access-parity/03-transactions.md) covers it as a feature.
- **Duplicate keys in one bulk copy or upsert list**: a caller error that each database reports in its own way.
- **Empty strings on Oracle**, which are `NULL` for the engine.

## Unit or integration

- **Unit**: pure logic (mappers, data readers, entities, helpers, `DbConnectionContext`, DI registration) and the
  failure paths of the base DAO, with a substituted `IDbConnectionFactory`.
- **Integration**: everything that runs SQL, on a real database through `Hector.Testing.Fixtures.<Provider>`. A unit
  test could only compare SQL text or simulate `DbConnection`: it would pin the implementation and not tell whether
  the statement works.

## Red tests

- A test always asserts the **expected** behaviour of the contract below, never today's wrong one.
- When it fails, it stays red, carries `[Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]` and a comment
  with the card number. The default suite excludes the category, so it stays green.
- One card per **cause**, opened when a red test confirms it, not from reading the code. Tests failing for the same
  cause name the same card. Cards follow [docs/agents/board.md](../../agents/board.md): type `Bug`, `area/*` labels.
- Whoever fixes the bug removes the trait in the same commit.
- **A test fails for its own reason only.** Two rules follow:
  - Arrange and verify through a plain `DbConnection`, not through the DAO method under test or another one.
  - A case that needs `ExecuteSelectQueryAsync` but is not about the connection runs it inside
    `ExecuteInTransactionAsync`: outside a transaction every select fails today (*Queries*, row 1).
- A case that fails is its own test method, not a row of a theory whose other rows pass.
- **Exception**: a bug that kills the process (the stack overflow in *Table types*, row 1) would hide the result of
  every other test. That test uses `Skip` with the link to the card.

## Contract

What every provider must do. *Today* comes from reading the code and is confirmed or corrected by the tests. Rows
marked "ok" are still tested.

### Bulk copy and upsert

| Case | Expected | Today, SQL Server | Today, Oracle |
|---|---|---|---|
| Empty list | returns 0, no statement run | runs the statement | bulk copy: invalid SQL; upsert: runs the statement |
| Upsert, entity without primary key | `NotSupportedException` | ok | the check never fires, `ON ()` is invalid |
| Upsert, entity with only key columns | inserts the new rows, ignores the existing ones | empty `UPDATE SET`, invalid SQL | same |
| Column matching | by `ColumnName`; properties without the attribute are ignored | bulk copy: by position, over every property | ok |
| Table name | schema of the options + escaped name | bulk copy: no schema, not escaped | bulk copy: not escaped |
| First item with a `null` value | saved as `NULL` | ok | bulk copy: `NullReferenceException` |
| Inside a transaction | takes part in it, follows its rollback | bulk copy: fails | ok |

PostgreSQL is expected to follow every row.

### Data round trip

Written with bulk copy and with upsert, then read back.

| Case | Expected | Risk seen in the code |
|---|---|---|
| Every `PropertyDbType`, with a value and with `NULL` | identical | Oracle upsert: `float`, `double` and `decimal` are sent empty |
| Strings with `<`, `&`, quotes, accents | identical | Oracle upsert: invalid XML |
| Decimals under the `it-IT` culture | identical | Oracle upsert must format with the invariant culture |
| `DateTime2` with milliseconds | kept | Oracle upsert: cut to the second |
| `byte[]`, a few bytes and 100 KB | identical | Oracle upsert: calls `HexToBlob` in the application schema |

- `DateTime` is tested with whole seconds only: Oracle `DATE` has no fraction and SQL Server `DATETIME` rounds.
- `HexToBlob` is not an Oracle function (`ORA-00904` on Oracle Free 23) and the library does not provide it. The
  upsert must need nothing installed in the database, so the tests do not create it.

### Queries and parameters

| Case | Expected | Today |
|---|---|---|
| Select outside a transaction | returns the rows | always throws: the command is created before the connection is opened |
| Select cancelled while reading | `OperationCanceledException` | may return a partial array with no error |
| Scalar with no row, or `NULL` | `default` | no row: ok; `NULL`: `InvalidCastException` |
| Scalar of another numeric type (`COUNT` read as `long`) | converted, as the select does | `InvalidCastException` |
| `NULL` read into a nullable type | `null` | single value (`string`, `int?`): throws |
| `NULL` read into a non-nullable type (`int`) | an exception naming the column | in a tuple it silently becomes `0` |
| Column whose name differs from `ColumnName` only in case | mapped; with two candidates the exact match wins | ignored: the property keeps its default value |
| Parameter with a `null` value | sent as `NULL` | passed without converting it to `DBNull` |
| `byte` parameter | supported | `NotSupportedException` |
| `DateTime` parameter of unspecified kind on PostgreSQL | saved and read back identical | probably rejected by Npgsql |
| Parameters in another order than their placeholders, or one used twice | bound by name | Oracle binds by position |

The criterion: data is never lost silently. It arrives right, or there is a clear error. The name matched is the
entity's `ColumnName`, or the property name when `ColumnName` is not set. Case matters most with `IgnoreEscape`:
PostgreSQL then returns lower-case names.

### Transactions

For `ExecuteInTransactionAsync`, `ExecuteNonQueryAsync` and `DbConnectionContext`.

| Case | Expected | Today |
|---|---|---|
| The action completes | committed, rows visible from another connection | ok |
| The action throws | rolled back, the original exception propagates | ok |
| The connection cannot be opened | the original error propagates | hidden by "Please create and open the connection first" |
| The rollback fails too | the original exception propagates, nothing is committed | the rollback's exception propagates, and closing **tries to commit** |
| The commit fails | the error propagates, the status is not `Committed` | the status is `Committed` |
| `CloseAsync` with an open transaction | rolled back, as `Dispose` does | **committed** |
| Nested block on a transactional DAO | joins the outer transaction, one commit at the end | ok |

### Readers, entities and type mapping

| Case | Expected | Today |
|---|---|---|
| `[EntityPropertyInfo(MaxLength = 5, DbType = String)]` | valid in any order | throws when `MaxLength`, `NumericPrecision` or `NumericScale` comes before `DbType` |
| `GetOrdinal` with an unknown name | `IndexOutOfRangeException`, as in ADO.NET | `-1` in the base reader, `ArgumentOutOfRangeException` in the entity one |
| `GetValue` on a `null` property | `DBNull.Value`, as in ADO.NET | `null` |
| `NextResult` | `false`: there is one result | `NotImplementedException` |
| `HasRows` | tells whether there are rows | `NotImplementedException` |
| SQL type of a string without `MaxLength` | a type valid for the provider | `NVARCHAR(-1)` on SQL Server, `NVARCHAR2(-1)` on Oracle |

### Table types (SQL Server)

`TableTypeHelper` creates the types the SQL Server upsert relies on.

| Case | Expected | Today |
|---|---|---|
| `CreateTableTypeSqlDefinition<T>()` | the SQL definition | stack overflow |
| Column order | by `ColumnOrder`, as in the upsert | property order: when it differs, the upsert writes to the wrong columns or fails |
| Schema of the type | the one of the options, where the upsert looks for it | the user's default schema |
| String without `MaxLength` | `NVARCHAR(MAX)` | `NVARCHAR(-1)`, invalid |
| Creation from an assembly, run twice | the second run does nothing | the first one already fails, for the select bug |
| Same, with `byte[]`, `byte` or `Numeric` properties | the second run does nothing | unknown types, or always seen as different |
| Entity changed after the creation | the type is dropped and recreated, in one transaction | tries to create it again and fails: it already exists |

## Decisions

1. **Integration tests are the main tool for the DAOs**, although `testing.md` calls them the fallback: the
   behaviour is what the database holds afterwards.
2. **One shared suite for the providers**, in the non-packable `Hector.Data.Tests.Shared`, as decision 9 of
   [hector-testing.md](../hector-testing.md) does for the fixtures. A behaviour is written once, and a provider that
   diverges turns red. Rejected: tests copied per provider; one project referencing the three providers, against
   "one test project per library".
3. **Provider test projects reference their fixture package and the shared suite**, an exception to "references
   only its library", recorded in `testing.md`.
4. **One container per test project, one Lease per test class.** Tests of a class share the Test Database, so every
   table is emptied **before** each test: rows of a failed test stay until the next one. Distinct keys per test were
   rejected because extra or duplicated rows would go unseen; a rolled-back transaction, because commit and rollback
   are under test. xUnit runs the tests of one class sequentially in its default mode; if the `all` mode of xUnit 4
   is ever enabled, these classes need `DisableParallelization`.
5. **Red tests are kept and filtered out by trait.** Leaving them unmarked would hide new failures among the known
   ones; `Skip` would never run them, so nobody would notice a bug that is gone.
6. **On Oracle a Test Database is a pluggable database** (see [part 3](03-oracle-fixtures.md)).
