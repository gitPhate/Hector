# Excel refactor — third review

**Date:** 2026-10-11
**Branch:** `feature/excel-refactor` (HEAD `cfbe3ea`)
**Subject:** full review of `Hector.Excel` (reader and writer) after the fixes from
[excel-refactor-second-review.md](excel-refactor-second-review.md)

Items already closed as won't fix in the second review (1.1 async-only destinations, P1, P3) are
not repeated here. Every bug in section 1 was reproduced with throwaway tests on `net10.0`
(since deleted).

---

## 1. Confirmed bugs

### 1.1 Numbers stored as text are converted with the current culture (high)

`ExcelReader.ReadValue` falls through to `cellValue.ConvertTo(propertyType)`
(`ExcelReader.cs:390`), which calls `Convert.ChangeType(value, type)` with no format provider
(`src/Hector/ExtensionMethods/MiscExtensionMethods.cs`), so the current culture is used.

Reproduced under `de-DE`:

| Cell | Property type | Result |
|---|---|---|
| text `"1.5"` | `decimal` | `15` |
| numeric `1.5` | `string` | `"1,5"` |

The first case is silent data corruption. The rest of the reader already uses the invariant
culture (Guid, TimeSpan, DateTimeOffset, date serials stored as text).

**Fix:** convert with `CultureInfo.InvariantCulture` in the reader, or expose a culture on
`ExcelReaderOptions`.

### 1.2 A formula error cell aborts the whole read (high)

A cell holding `#N/A`, `#DIV/0!` and so on makes Sylvan throw
`Sylvan.Data.Excel.ExcelFormulaException`. The `catch` filter in `ReadValue`
(`ExcelReader.cs:393`) only covers `InvalidCastException`, `FormatException`,
`OverflowException` and `ArgumentException`, so `ConversionErrorHandler` is never called and the
enumeration ends. Error cells are common in user files (failed VLOOKUPs).

The `catch` block also calls `reader.GetValue(ordinal)` again (`:395`). When the original
exception came from `GetValue`, that second call throws again without any row or column context.

**Fix:** check `reader.GetExcelDataType(ordinal) == ExcelDataType.Error` before reading and pass
it to `ConversionErrorHandler` (with a null `CellValue`, or the error code). Don't call
`GetValue` again inside the `catch`.

### 1.3 Rows after a blank row are silently dropped (medium)

`EnumerateRows` stops at the first row with `RowFieldCount == 0` (`ExcelReader.cs:135-138`).
A sheet with rows `x`, blank, `after` reads back as `[x]` only.

**Fix:** skip empty rows and keep reading. If stopping is the intended behaviour, document it on
the public methods, since losing data without any error is the dangerous part.

### 1.4 Excel number formats crash width measurement mid-write (medium)

`ColumnWidthAccumulator.FormatValue` (`ColumnWidthAccumulator.cs:102`) passes the Excel number
format to .NET's `IFormattable.ToString(format)`. Excel and .NET format codes differ, and some
natural Excel formats throw `FormatException`:

| `TypeFormatMap` entry | Why it throws |
|---|---|
| `DateOnly` → `"dd/mm/yyyy"` | .NET reads `mm` as minutes; `DateOnly` rejects time specifiers |
| `TimeOnly` → `"h:mm AM/PM"` | `M` is a month specifier; `TimeOnly` rejects date specifiers |

The exception happens after rows are flushed, so the caller gets a truncated file. When the
format doesn't throw, the measured text is still only an approximation (e.g. `mm` on `DateTime`
measures minutes, not months).

**Fix:** catch `FormatException` in `FormatValue` and fall back to `ToString()`.

### 1.5 Get-only properties are written but cannot be read back (medium)

The writer exports computed properties such as `public int B => A * 2`. Reading the same type
back throws `ArgumentOutOfRangeException (Parameter 'name')` from FastMember, because the setter
call `typeAccessor[item!, column.Property.Name] = value` (`ExcelReader.cs:145`) is outside the
`try` in `ReadValue`.

`GetHierarchicalOrderedPropertyList` doesn't filter indexers either, which breaks both read and
write for a type that has one.

**Fix:** on read, skip properties without a public setter (or fail upfront with a message that
names the property); exclude indexers from the layout.

---

## 2. Inconsistencies and smaller issues

### 2.1 Reader behaves differently with and without `[ExcelField]` (low)

| Case | No attributes | With attributes |
|---|---|---|
| Sheet has a column the type lacks (with header) | throws `No properties found by name …` | ignored |
| Duplicate header names | last one silently wins | throws |
| `NoHeader` / `SkipHeader`, sheet narrower than the type | no check; fails per cell | clear error up front |

Pick one policy for each row.

### 2.2 `propertiesToExclude` comparison differs by overload (low)

`ExcelFieldLayout.Resolve` uses `StringComparer.Ordinal` (`ExcelFieldLayout.cs:26`);
`ExcelWriter.PrepareColumns(DataTable, …)` uses `OrdinalIgnoreCase` (`ExcelWriter.cs:239`).

### 2.3 The 256-style cap rests on a wrong premise (low)

The `RowStyle` doc (`DTOs.cs:8-12`) and `ExcelStyleRegistry.MaxDistinctStyles` say a sheet
supports at most 256 distinct cell styles. Excel's limit is about 64,000 cell formats. The cap is
fine as a safeguard against a `RowStyle` that returns a new style per row, but the doc is wrong,
and past the cap styling is dropped silently.

### 2.4 Bold rows are measured as regular (low)

`BuildRow` (`ExcelWriter.cs:278`) and `BuildWorksheetOptionsAsync` (`:333`) always pass
`bold: false`, even when `RowStyle` returns a bold style. Those columns come out about 6% too
narrow.

### 2.5 Exact mode output is compressed with `Fastest` (low)

`ExcelColsXmlRewriter` creates every final entry with `CompressionLevel.Fastest`
(`ExcelColsXmlRewriter.cs:39`), while the other modes use SpreadCheetah's `Optimal`. Now that the
temp file itself is written with `Fastest`, the final rezip could use `Optimal`, so Exact files
are not noticeably bigger than the others.

### 2.6 `default(DateTime)` renders as `#####` (low)

`DateTime.MinValue` becomes a negative serial number, which Excel cannot display. DTOs often leave
dates unset. Consider writing an empty cell for dates before 1900-01-01.

---

## 3. Performance

| # | Where | Problem | Suggestion |
|---|---|---|---|
| P7 | `ExcelWriter.BuildWorksheetOptionsAsync` | For arrays and `DataTable`s, Auto (the default) and Sample measure every row in an extra pass: one reflection read and one string allocation per cell. 1M rows × 20 columns = 20M extra allocations. `SampleRows` is ignored for these sources. | Stop the measuring pass after `SampleRows` for Auto and Sample; keep the full pass for Exact only. |
| P8 | _Won't fix._ The P2 per-column cache was reverted instead (see P2 in the second review): the saving was never measured and the cache added state to the registry. Revisit only with a profile. | | |

---

## 4. Verified as sound

- Streaming paths and temp-file cleanup in Exact mode.
- The `<sheetData` splice in `ExcelColsXmlRewriter`, including a marker split across buffer
  boundaries.
- Header and row numbering is consistent across the three write paths (`RowStyle(1)` is the
  header, data starts at 2).
- `ExcelWriter` and `ExcelReader` hold no mutable state between calls, so a single instance is
  safe to share across threads.

---

## Recommended order of work

1. Culture-dependent conversion (1.1) and error cells (1.2): one corrupts data silently, the
   other breaks on common user files.
2. Blank rows (1.3) and format-measurement crashes (1.4): data loss and truncated output.
3. Get-only properties (1.5) and the reader policy alignment (2.1).
4. P7, then P8.
5. The rest as time allows.
