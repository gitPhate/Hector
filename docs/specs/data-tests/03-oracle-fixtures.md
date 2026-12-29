# 03. Hector.Testing.Fixtures.Oracle

New package with the same shape as `Hector.Testing.Fixtures.SqlServer`, defined in
[hector-testing.md](../hector-testing.md). Only the differences are listed here.

References: `Hector.Testing.Fixtures`, `Hector.Data.Oracle`, `Testcontainers.Oracle` (`4.17.0`, like the other
modules). `Hector.Testing.Fixtures` adds it to its `InternalsVisibleTo`.

## Test Database: a pluggable database per Lease

Measured on `gvenzl/oracle-free:23-slim-faststart`, with a table of 100,000 rows:

| | Cloned PDB | Schema copied with Data Pump |
|---|---|---|
| One copy | 5.4 to 6.1 s | 32 s (import only) |
| Four concurrent copies | 14.9 s in all | not measured |
| Drop | 1.8 s | 0.8 s |
| Limit | 16 PDBs, `ORA-65010` beyond | none met |

A PDB is a real private copy: the schema has the same name in every Lease, as on the other providers, so application
SQL that names it keeps working. With one schema per Lease the name would change every time.

## `OracleTestContainer`

- `Image = "gvenzl/oracle-free:23-slim-faststart"`; ready in about 15 to 20 s once pulled.
- `DatabaseName` is the PDB created at start. `ConnectionStringFor` targets a PDB by its service name.
- Maintenance commands run in the root container as `SYS`, without pooling.
- `CloneDatabaseAsync(source, target)`: `CREATE PLUGGABLE DATABASE … FROM … FILE_NAME_CONVERT`, then open. The image
  runs in `NOARCHIVELOG`, so the source must be open **read only**.
- `DropDatabaseAsync`: `CLOSE IMMEDIATE`, then `DROP … INCLUDING DATAFILES`. Open sessions do not block it.
- `RestoreDatabaseDumpAsync`: `impdp` of a Data Pump file; `internal BackupDatabaseAsync`: `expdp`. Both tools are in
  the image. The dump folder is mounted read-only, as on the other providers.

## `OracleDatabaseOptions`

- `Schema`: the user that owns the tables, created in every Template and used by the Lease's connection string.
- `DumpFilePath`: a Data Pump `.dmp`. `DumpSchema`: the schema inside it, remapped to `Schema` when they differ.

## `SharedOracleTestServer`

- A Template is built once, then reopened read only.
- **13 concurrent Leases**: 16 PDBs, minus the image's `FREEPDB1` and the two Templates. When all are taken,
  `AcquireAsync` waits for a release instead of failing with `ORA-65010`; its `CancellationToken` ends the wait. A
  failed clone or a released Lease gives its place back.

## `OracleFixtureRunner`

Same outcome as the other runners: the rows go in with no trigger or foreign key firing, and a failing statement
leaves no row behind. Oracle needs two differences:

- **DDL commits implicitly.** Disabling triggers and constraints inside the transaction would commit it, so they are
  disabled before it and enabled again after it, **also when the file fails**.
- **A statement is sent without its final `;`**, which the driver rejects.

**Accepted limit: inconsistent data.** A file whose statements all succeed but whose rows break a constraint (a child
without its parent) fails only when the constraints are enabled again. SQL Server rolls everything back at that point;
on Oracle the rows are already committed. The runner enables everything else, then throws: the rows stay and the broken
constraint stays disabled. The error still fails the fixture, and the Test Database is a private copy, dropped with its
Lease.

## Tests

`Hector.Testing.Fixtures.Oracle.Tests` derives the base classes of `Hector.Testing.Fixtures.Tests.Shared`, plus:

| Class | Behaviours |
|---|---|
| `SharedOracleTestServerIntegrationTests` | With every place taken, `AcquireAsync` completes once a Lease is released; a cancelled wait throws `OperationCanceledException` and loses no place. |
| `OracleDumpRestoreIntegrationTests` | A dump whose schema differs from `Schema` is restored into `Schema`. |
| `OracleFixtureRunnerIntegrationTests` | A failing statement leaves no row and the constraints enabled. A file whose rows break a foreign key throws. A trigger does not fire during the file and fires again afterwards. |

`FixtureRunnerTestsBase` needs a change: it expects the suspend and resume statements inside the one
`ExecuteInTransactionAsync`, nothing on the outer DAO, and each statement with its `;`. That holds for SQL Server and
PostgreSQL only, so those expectations move to the two projects (Oracle states its own) and the rest stays shared.

`SharedTestServerTestsBase` needs a smaller one: it counts the databases left after a release from the connection of
another Lease. On Oracle a PDB sees only itself, so that count would fail for the application user (`ORA-00942`) and
always be 0 for `SYS`. The base class gets a virtual `GetObserverConnectionString`, which returns the Lease's own
connection string; only Oracle overrides it, to count from the root container. The SQL Server and PostgreSQL classes do
not change.

## Acceptance criteria

- The package offers every public type its SQL Server counterpart does.
- `Hector.Testing.Fixtures.Oracle.Tests` is green, and so are the two existing provider suites.
