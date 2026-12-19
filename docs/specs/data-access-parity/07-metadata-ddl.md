# 07. Metadata and DDL

Priority: **P2** (7.1 to 7.3), **P3** (7.4 to 7.6)

## Problem

Hector cannot inspect the database schema nor create it from entities. Only SqlServer has a narrow
helper (`TableTypeHelper`, table types for upsert). Apps that own their schema, test fixtures that
create tables, and migration tools need both.

Kyklos reference: `IAsyncDao.GetMetadataForTableAsync`, `GetMetadataForQueryAsync`,
`GetDbIndexesMetadataForTableAsync`, `GetForeignKeysMetadataForTableAsync`, `GetTableNamesForSchema`,
`AsyncDaoExtMethods.TableExistsAsync`, `GetColumnNamesForTableAsync`, `CreateTableAsync`,
`DropTableAsync`, `TruncateTableAsync`, `GenerateSqlScriptsFor*`, `ExecDDLScriptsForTablesAsync`,
`DDL/Fluent/*`, `SortTablesByDependecies`, `CreateStagingTablesAsync`, `CopyTableDataByKeysAsync`,
`MoveTableDataByKeysAsync`.

## Requirements

### 7.1 Schema introspection (P2)

```csharp
Task<bool> TableExistsAsync(string tableName, string? schema = null, CancellationToken cancellationToken = default);
Task<string[]> GetTableNamesAsync(string? schema = null, Func<string, bool>? filter = null, CancellationToken cancellationToken = default);
Task<DbColumnMetadata[]> GetColumnsAsync(string tableName, string? schema = null, CancellationToken cancellationToken = default);
Task<DbColumnMetadata[]> GetColumnsForQueryAsync(string query, SqlParameter[]? parameters = null, CancellationToken cancellationToken = default);
Task<DbIndexMetadata[]> GetIndexesAsync(string tableName, string? schema = null, CancellationToken cancellationToken = default);
Task<DbForeignKeyMetadata[]> GetForeignKeysAsync(string tableName, string? schema = null, CancellationToken cancellationToken = default);

public record DbColumnMetadata(string Name, int Ordinal, Type ClrType, string ProviderTypeName, bool IsNullable, bool IsPrimaryKey, int? MaxLength, int? Precision, int? Scale);
public record DbIndexMetadata(string Name, bool IsUnique, bool IsPrimaryKey, string[] Columns);
public record DbForeignKeyMetadata(string Name, string[] Columns, string ReferencedSchema, string ReferencedTable, string[] ReferencedColumns);
```

- Kyklos returns `DataTable` for column metadata; Hector returns typed records.
- `GetColumnsForQueryAsync` uses `CommandBehavior.SchemaOnly | KeyInfo` and does not fetch rows.
- Table names are compared using the provider's case rules (Oracle upper-case unquoted names).

### 7.2 Entity vs database comparison (P2)

```csharp
Task<SchemaDiff> CompareEntityWithTableAsync<T>(string? tableName = null, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- Reports missing table, missing columns, extra columns, type/length/nullability mismatches,
  missing indexes. Read-only; does not alter anything. Useful for startup checks.

### 7.3 DDL generation from entities (P2)

```csharp
public interface IDdlGenerator
{
    string CreateTable(EntityDefinition entity, string? tableName = null, bool ifNotExists = false);
    string DropTable(string tableName, bool ifExists = false);
    string[] CreateIndexes(EntityDefinition entity, string? tableName = null);
    string[] CreateUniqueConstraints(EntityDefinition entity, string? tableName = null);
    string[] CreateForeignKeys(EntityDefinition entity, string? tableName = null);
    string CreateSequence(string name, long startWith = 1, long incrementBy = 1);
}

IDdlGenerator IAsyncDao.Ddl { get; }

Task CreateTableAsync<T>(string? tableName = null, bool ifNotExists = true, CancellationToken cancellationToken = default) where T : IBaseEntity;
Task CreateTablesAsync(Type[] entityTypes, bool ifNotExists = true, CancellationToken cancellationToken = default);
Task DropTableAsync(string tableName, bool ifExists = true, CancellationToken cancellationToken = default);
Task TruncateTableAsync(string tableName, CancellationToken cancellationToken = default);
```

- `CreateTable` uses `MapDbTypeToSqlType`, `DefaultValue`, nullability, PK; column order follows `ColumnOrder`.
- `CreateTablesAsync` creates all tables first, then indexes and unique constraints, then foreign
  keys, so order of `entityTypes` does not matter.
- `ifNotExists` / `ifExists` need provider-specific text (SqlServer `IF OBJECT_ID(...)`, Oracle a
  PL/SQL block catching ORA-00955 / ORA-00942).
- `TruncateTableAsync` runs with `NoTransaction` (03) on providers where `TRUNCATE` commits implicitly.
- `TableTypeHelper` (SqlServer) moves behind the same generator as a provider-specific extra.

### 7.4 Dependency ordering (P3)

```csharp
Type[][] SortEntitiesByDependencies(IEnumerable<Type> entityTypes);   // groups; each group depends only on earlier ones
```

- Based on `EntityForeignKeyAttribute` (06.4). Cycles throw with the list of involved entities.
- Used for create (in order), drop and delete-all (reverse order), and data copy.

### 7.5 Staging tables for upsert (P3)

- Kyklos `UseStagingForUpsertAttribute` + `IStagingDataPopulator`: the bulk upsert copies rows into
  a persistent staging table, then runs a set-based `MERGE` from it.
- Hector's SqlServer upsert already uses table-valued parameters and Oracle uses XML, which cover
  the same need without staging tables. **Only implement if** volumes exceed what TVP/XML handle;
  measure first.

### 7.6 Copy/move data between tables (P3)

```csharp
Task<int> CopyTableDataByKeysAsync<T>(string sourceTable, string targetTable, object[][] keys, CancellationToken cancellationToken = default) where T : IBaseEntity;
Task<int> MoveTableDataByKeysAsync<T>(string sourceTable, string targetTable, object[][] keys, CancellationToken cancellationToken = default) where T : IBaseEntity;
```

- `INSERT INTO target SELECT ... FROM source WHERE key IN (...)`, chunked by parameter limit;
  move also deletes from source in the same transaction. Typical use: archive tables.

## Acceptance criteria

- `CreateTablesAsync` on a set of entities with FKs succeeds in any input order, on both providers.
- `GetColumnsAsync` on a table created by `CreateTableAsync<T>` returns metadata equal to the entity
  definition (`CompareEntityWithTableAsync` reports no differences).
- `CreateTableAsync(ifNotExists: true)` twice does not fail.
- `SortEntitiesByDependencies` throws on a cycle and names the entities.

## Open questions

1. Kyklos has a fluent DDL builder (`IDDLScriptBuilder`: create table/view/sequence, drop view).
   Is the generator interface above enough, or is the fluent form wanted?
2. Is view generation from `ViewPropertyInfoAttribute` needed (06.5)?
3. Is 7.5 (staging) needed at all given TVP/XML upserts?
