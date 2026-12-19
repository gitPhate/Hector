# 09. Kyklos tools not ported

These Kyklos.BCL.Data tools are deliberately left out of `Hector.Data`. Each can be reconsidered
when a concrete consumer needs it; open a card with the use case.

| Kyklos tool | Location | Reason |
|---|---|---|
| Query builder, `SqlExp`, joins, `IUpdateTableBuilder`, `IStoredProcedure`, `ISqlScript` builders | `Kyklos.Kernel.Data.Async/SqlBuilders`, `Kyklos.Kernel.Data/Query` | Separate spec (to be written). |
| Provider packages (MySQL, PostgreSQL, SQLite, MariaDB, DB2iSeries, AS400) | `Kyklos.Kernel.Data.Async.*` | Out of scope; added on demand following the SqlServer/Oracle pattern. |
| Async `DbDataAdapter` port | `Kyklos.Kernel.Data.Async/DataAdapters` | ~6,000 lines copied from the BCL. If `DataTable` is needed (02.7), `DataTable.Load(reader)` is enough. |
| `DataTable` / `DataSet` extensions, state stores | `Kyklos.Kernel.Data/DataSets`, `KKDataExtMethods` (DataTable part) | Hector works with entities and arrays, not `DataSet`s. |
| Pivot / unpivot of `DataTable` | `Support/Pivoting` | Presentation concern, not data access. |
| Console/stream printing of tables (`PrintToConsole`, ASCII borders) | `Support/PrintDataExtensions` | Debug utility; not a data access concern. |
| Grouping helpers (`EntityGroupKey`) | `Support/Grouping` | LINQ `GroupBy` covers it. |
| `KLightDataSet` + ProtoBuf serialization, `KLightQueryDefinition` | `Kyklos.Kernel.Data.Entities.KLightDataSet` | Kyklos-specific transport format. |
| Lookup items, options lists | `Kyklos.Kernel.Data.Entities/Lookup`, `Common` | UI models, not data access. |
| Multilanguage entities (`EntityWithLanguageSupport`, `*AssociatedLngAttribute`) | `Kyklos.Kernel.Data.Entities/Language`, `Attributes` | Kyklos domain convention; revisit if a Hector consumer has localised tables (06, open question 3). |
| Serialization modes for entities | `Kyklos.Kernel.Data.Entities/Serialization` | Kyklos-specific. |
| CSV writer (RFC 4180) | `Kyklos.Kernel.Data/Rfc4180` | General utility; belongs in `Hector` core if wanted, not in `Hector.Data`. |
| Excel reader | `Kyklos.Kernel.ExcelSupport` | `Hector.Excel` already exists. |
| Compact XML formatter for entities | `Support/XML` | Oracle upsert already has `EntityXMLSerializer`. |
| `SerialWriterAsyncDao` (Akka actor that serializes writes) | `Kyklos.Kernel.Data.Async.SerialWriter` | Akka dependency; a `SemaphoreSlim`-based decorator (05.2) can do the same if ever needed. |
| Runtime type generation (`DynamicDbItemTypeFactory`, dynamic PK/staging types) | `Kyklos.Kernel.Data.Async/Dynamic` | Reflection.Emit; dictionaries (02.6) cover dynamic results. |
| `CloneDao()` | `IAsyncDao` | Hector's dao is stateless after construction (05.4). |
| `rollbackOnError` flag on every method | `IAsyncDao` | No known use for `false` (03, open question 3). |
| `ConnectionWithTransactionPool` | `Support/ConnectionWithTransactionPool.cs` | Superseded in Kyklos itself by `KConnTxContext`; Hector has `DbConnectionContext`. |
| `IDbSequenceManager` (sync) | `Sequences` | Sync API; replaced by 02.5. |
