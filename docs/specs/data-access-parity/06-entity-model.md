# 06. Entity model

Priority: **P1** (6.1, 6.2), **P2** (6.3 to 6.7)

## Problem

Hector's attributes describe only column name, type, nullability, primary key, length and
precision. They cannot express concurrency control, computed/read-only columns, defaults, indexes,
constraints or views, so CRUD (01) and DDL (07) have nothing to work with.

Kyklos reference: `Attributes/*`, `Entities/IAuditableEntity`, `AuditFieldNames`,
`Kyklos.Kernel.Data.Entities` (`BaseEntityWithKey`, `GenericEntityWithKey`, `ISupportsRowVersioning`),
`KKDataExtMethods.TruncateStringPropertiesToMaxLength`, `SetDefaultValuesForNullFields`.

## Requirements

### 6.1 Row version (P1)

- `EntityPropertyInfoAttribute.IsRowVersion` (bool). Allowed types: `int`, `long`.
- Setting both `IsPrimaryKey` and `IsRowVersion` throws `InvalidOperationException` at attribute
  validation (when `EntityDefinition` is built), not in the setter: setter order on attributes is
  not guaranteed.
- At most one row-version property per entity; more than one throws when building `EntityDefinition`.
- `EntityDefinition` exposes `EntityPropertyInfo? RowVersionProperty`.
- Used by 01 (update with optimistic concurrency) and by upsert (the provider `MERGE` increments it).

### 6.2 Read-only columns (P1)

- `EntityPropertyInfoAttribute.IsReadOnly`: the column is read by selects but never written
  (identity, computed, server-filled columns).
- `EntityDefinition` exposes `WritableProperties` (all but read-only and row-version) for inserts/updates.
- `EntityDbDataReader` (bulk copy) skips read-only columns.

### 6.3 Default value and note (P2)

- `DefaultValue` (object?): used by DDL generation (07) as `DEFAULT <literal>` and by
  `SetDefaultValuesForNullFields` (6.7).
- `Note` (string?): column comment in DDL.
- `ApplyEscape` (bool, per column): force escaping for reserved-word column names even when the
  dao has `IgnoreEscape = true`.

### 6.4 Indexes and constraints (P2)

```csharp
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class EntityIndexAttribute : Attribute { public string Name { get; set; } public string[] Properties { get; set; } public bool IsUnique { get; set; } }

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class EntityUniqueConstraintAttribute : Attribute { public string? Name { get; set; } public string[] Properties { get; set; } }

[AttributeUsage(AttributeTargets.Property)]
public class EntityForeignKeyAttribute : Attribute
{
    public string? ConstraintName { get; set; }
    public Type? ReferencedEntity { get; set; }       // either this ...
    public string? ReferencedTable { get; set; }      // ... or this
    public string? ReferencedProperty { get; set; }   // property of ReferencedEntity; default = its single PK
    public string? ReferencedColumn { get; set; }     // column of ReferencedTable
}
```

- `Properties` reference **property names**, resolved to column names by `EntityDefinition`.
  An unknown property name throws when building the definition.
- Setting both `ReferencedEntity` and `ReferencedTable` (or both property and column) throws.
- `EntityDefinition` exposes `Indexes`, `UniqueConstraints`, `ForeignKeys` as arrays.
- Consumers: DDL generation (07), dependency ordering of tables (07), error messages (04).

### 6.5 Views (P2)

- `EntityInfoAttribute.IsView` already exists. Writes (insert/update/delete/upsert/bulk) on a view
  entity throw `NotSupportedException`.
- `ViewPropertyInfoAttribute : EntityPropertyInfoAttribute` with `TableAlias` and `FieldExpression`,
  so DDL (07) can generate `CREATE VIEW` from the entity. Only needed if 07.4 view generation is kept.

### 6.6 Audit and base entities (P2)

```csharp
public interface IAuditableEntity : IBaseEntity
{
    DateTime CreationDate { get; set; }      // UTC
    string CreationUser { get; set; }
    DateTime LastChangeDate { get; set; }    // UTC
    string LastChangeUser { get; set; }
    bool? IsActive { get; set; }
}

public interface IEntityWithKey<TKey> : IBaseEntity { TKey Id { get; set; } }
public interface ISupportsRowVersioning : IBaseEntity { int RowVersion { get; set; } }
```

- Hector defines the contracts only. Abstract base classes (`BaseEntityWithKey<TKey>`) are optional
  conveniences with the attributes pre-applied.
- Audit fields are **not** filled by the dao automatically in Kyklos. Proposal: an optional
  `IAuditContext { string CurrentUser { get; } }` in `AsyncDaoOptions`; when set, insert/update/upsert
  fill the audit fields. See open question 2.

### 6.7 Entity helpers (P2)

```csharp
public static void TruncateStringsToMaxLength<T>(this T entity) where T : IBaseEntity;
public static void SetDefaultValuesForNullFields<T>(this T entity) where T : IBaseEntity;
public static void Validate<T>(this T entity) where T : IBaseEntity;   // throws MaxLengthExceededException / NotNullConstraintException (04.3)
public static object[] GetPrimaryKeyValues<T>(this T entity) where T : IBaseEntity;
public static string GetPrimaryKeyValuesAsString<T>(this T entity) where T : IBaseEntity;   // for messages
```

- All based on `EntityDefinition<T>` (cached per type), using `TypeAccessor`, no per-call reflection.

### 6.8 `PropertyDbType`

- Kyklos has `DateTimeExt` where Hector has `DateTime2`. No change needed; mention in the migration
  notes for code moving from Kyklos.

## Acceptance criteria

- `EntityDefinition` construction fails with a clear message for: PK + row version on the same
  property, two row-version properties, index on an unknown property, FK with both entity and table.
- Read-only properties are absent from generated insert/update SQL and from bulk-copy columns.
- `Validate()` on an entity with a too-long string throws `MaxLengthExceededException` naming the column.
- `EntityDefinition<T>` is built once per type (cache test).

## Open questions

1. Kyklos uses its own `UtcDateTime` for audit dates. Use `DateTime` (UTC by convention) or `DateTimeOffset`?
2. Should the dao fill audit fields automatically (needs an audit context), or leave it to the caller?
3. Multilanguage entities (`EntityAssociatedLngAttribute`, `PropertyAssociatedLngAttribute`,
   `EntityWithLanguageSupport`): needed? Kept out of this spec until a consumer asks (see 09).
