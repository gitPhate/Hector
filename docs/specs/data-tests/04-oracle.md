# 04. Hector.Data.Oracle

Code: `src/Hector.Data.Oracle`. Needs the shared suite of [part 2](02-sqlserver-postgresql.md) and the fixtures of
[part 3](03-oracle-fixtures.md). The contract is in the [README](README.md).

## `Hector.Data.Oracle.Tests`

| Class | Kind | Behaviours |
|---|---|---|
| derived shared classes | integration | The suite, with the overrides for Oracle's own bugs. |
| `OracleAsyncDaoHelperTests` | unit | `GetNumericPrecision` for each numeric type; escaping. |
| `DIExtensionsTests` | unit | `AddOracleAsyncDao` with options and with options read from configuration resolves the Oracle types. `AsyncDaoFactory` creates an `OracleAsyncDao` (the existing test, moved). |

`EntityXMLSerializer` gets **no tests of its own**: it is internal, and its XML is not a result the caller sees. The
round trip through the upsert covers it, and keeps holding if the upsert stops using XML.

## Expected red tests

Most Oracle differences sit in the upsert: missing key check, only-key entities, decimals sent empty, unescaped XML,
milliseconds, `HexToBlob`. They are separate causes, so separate cards. The per-group entities of part 2 keep them
apart: an entity with a `byte[]` fails as a whole, whatever its other columns hold.

The upsert also leaves the column names unescaped, so on the mixed-case columns of the shared entities every upsert
fails for that alone. `OracleUpperCaseUpsertIntegrationTests` repeats the upsert cases on upper-case columns, which
lets the other causes show.

The shared bulk copy tests pass the table name already escaped, so that only one test fails for the missing escaping.

## Acceptance criteria

- The project derives every base class of the shared suite, and every shared row of the contract has a test.
- Each red test carries the trait and an open card. The default suite is green, and so is the integration one with
  `KnownBug` excluded.
