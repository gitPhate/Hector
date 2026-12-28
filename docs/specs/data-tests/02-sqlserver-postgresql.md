# 02. Shared suite, SQL Server and PostgreSQL

Code: `src/Hector.Data.SqlServer`, `src/Hector.Data.PostgreSQL`. The contract is in the [README](README.md).

## `Hector.Data.Tests.Shared`

Non-packable class library shaped like `Hector.Testing.Fixtures.Tests.Shared`, referencing `Hector.Testing.Fixtures`;
in `Hector.slnx` under `/Testing/Data/`. It holds the test entities and one abstract class per area. Each provider
project derives one class per base, in `IntegrationTests/`, with the `Integration` trait on the derived class.

| Base class | Contract section |
|---|---|
| `BulkCopyIntegrationTestsBase` | *Bulk copy and upsert*, *Data round trip* |
| `UpsertIntegrationTestsBase` | *Bulk copy and upsert*, *Data round trip*; existing rows updated, new ones inserted, in one call |
| `QueryIntegrationTestsBase` | *Queries and parameters*: the rows that need a database |
| `TransactionIntegrationTestsBase` | *Transactions*: commit, rollback, nested block, each checked from another connection |
| `TypeMappingIntegrationTestsBase` | A table created from `MapDbTypeToSqlType` for every `PropertyDbType` is accepted by the database; a string without `MaxLength` too |

The provider supplies:

- its shared test server, registered as an assembly fixture;
- the DDL of the test tables, **written by hand** in `PrepareDatabaseAsync`: a mapping bug must break only the type
  mapping tests;
- a `DbConnection` factory, to arrange and verify without the DAO.

A class fixture takes the Lease and resolves `IAsyncDao` from the provider's real DI registration. The base class
empties the tables in `InitializeAsync`.

**Overriding for a bug.** Test methods are `virtual`. When only one provider fails, its derived class overrides the
test, calls the base, and adds the `KnownBug` trait and the card number.

### Test entities

One cause must not turn unrelated tests red, so there is no single entity with every type:

- **round trip**: one entity and table per group (numbers, text, dates, binary, boolean);
- **special shapes**: no key; only key columns; properties declared in a different order from `ColumnOrder`, plus one
  without the attribute; a table and columns whose names need escaping; a table outside the default schema.

## `Hector.Data.SqlServer.Tests`

| Class | Kind | Behaviours |
|---|---|---|
| derived shared classes | integration | The suite. The table types of the upsert are created by hand in the DDL, so an upsert test does not depend on `TableTypeHelper`. |
| `TableTypeHelperTests` | unit | The definition of an entity: columns, order, nullability, sizes. Rows 1 to 4 of *Table types*; row 1 uses `Skip`. |
| `TableTypeHelperIntegrationTests` | integration | The rows run against the database. The helper gets a transactional DAO, so the select bug does not hide the others; one test uses a plain DAO. An upsert works on a type created by the helper. |
| `SqlServerAsyncDaoHelperTests` | unit | `GetNumericPrecision` for each numeric type; `[` `]` escaping. |
| `DIExtensionsTests` | unit | `AddSqlServerAsyncDao` with options and with options read from configuration resolves the SQL Server types. `AsyncDaoFactory` creates a `SqlServerAsyncDao`; it replaces the only existing test, whose `NotBeNull` is weak. |

`SqlBulkCopy` may already escape the table name by itself: the test decides whether that row is a bug.

## `Hector.Data.PostgreSQL.Tests`

| Class | Kind | Behaviours |
|---|---|---|
| derived shared classes | integration | The suite, plus an entity mapped with `IgnoreEscape` (lower-case column names). |
| `PostgreSQLInsertBuilderTests`, `PostgreSQLAsyncDaoHelperTests`, `PostgreSQLAsyncDaoTests` | unit | Kept as they are. |
| `DIExtensionsTests` | unit | As SQL Server. |

## Acceptance criteria

- Both provider projects derive every base class of the shared suite.
- Every row of the contract has a test on both providers; *Table types* on SQL Server only.
- Each red test carries the trait and an open card. The default suite is green, and so is the integration one with
  `KnownBug` excluded.
