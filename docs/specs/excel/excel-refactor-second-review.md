# Excel refactor — second review

**Date:** 2026-10-10
**Branch:** `feature/excel-refactor` (HEAD `adc5903`)
**Subject:** review of the SpreadCheetah/Sylvan rewrite of `Hector.Excel` after the fixes from
[excel-refactor-review-assessment.md](excel-refactor-review-assessment.md)

Most items from the first assessment (1.1–1.5) are fixed at HEAD. This document lists what is
still wrong or worth improving. Findings 1 and 2 were reproduced with throwaway tests on
`net10.0` (since deleted). Everything else comes from reading the code and is marked where it
still needs a test to confirm.

---

## 1. Confirmed bugs — fix these

### 1.1 Writing to an async-only stream fails in every `AutoFitMode` (high)

Reproduced with a non-seekable stream that throws on synchronous `Write`/`Flush`. This is how
ASP.NET Core `Response.Body` behaves by default (`AllowSynchronousIO = false`).

- **Sample / Auto:** throws from `SpreadCheetah.Spreadsheet.DisposeAsync`. The zip entry stream
  is disposed synchronously, which writes the data descriptor with a synchronous
  `ZipArchiveEntry.WriteDataDescriptor()` call.
- **Exact:** throws from `ExcelColsXmlRewriter.RezipWithColumnWidthsAsync`
  (`ExcelColsXmlRewriter.cs:31-32`). `using ZipArchive` disposes synchronously and writes the
  central directory and data descriptors with sync I/O.

```
System.InvalidOperationException : sync Write
   at System.IO.Compression.ZipArchiveEntry.WriteDataDescriptor()
   at System.IO.Compression.ZipArchiveEntry.DirectToArchiveWriterStream.Dispose(Boolean disposing)
   ...
   at SpreadCheetah.Spreadsheet.DisposeAsync()            // Sample
   at System.IO.Compression.ZipArchive.Dispose(Boolean)   // Exact
```

**Impact:** rows are already flushed to the caller's stream when it throws, so the client gets a
truncated file.

**Decision: won't fix.** Async-only destinations are unsupported; the limitation is documented in
the `<remarks>` of the three `ExcelWriter.CreateExcelFileAsync` overloads. The options below were
considered and rejected (temp-file buffering adds I/O and complexity for a case callers can handle
with a buffering stream).

**Fix options (rejected):**
- Write to a temp file (or `FileBufferingWriteStream`), then `CopyToAsync` into the caller's
  stream. Exact mode already has a temp file; it could rezip into a second one.
- For Exact on `net10.0`: `ZipArchive.CreateAsync` / `DisposeAsync` and `ZipArchiveEntry.OpenAsync`.
- At minimum, document that callers must pass a buffering stream.

### 1.2 Hyperlinks longer than 255 characters abort the write (high)

`ExcelValueMapper.TryGetHyperlink` (`ExcelValueMapper.cs:24`) accepts any `http(s)` string, and
`ToHyperlinkCell` passes it to `Formula.Hyperlink`. SpreadCheetah rejects it:

```
System.ArgumentException : The hyperlink friendly name can not be more than 255 characters. (Parameter 'friendlyName')
```

The exception happens mid-write, after earlier rows are flushed, so the file is truncated.

**Fix:** `TryGetHyperlink` returns `false` when `text.Length > 255`, so the value is written as
plain text.

### 1.3 Style guard still throws mid-write (medium, carried over from 2.2)

`ExcelStyleRegistry.GetOrAdd` (`ExcelStyleRegistry.cs:32-38`) still throws at the 257th distinct
style, after rows have been flushed. Either fail before the first row is written, or degrade
(fall back to no style) instead of throwing.

---

## 2. Reader bugs (from reading the code)

### 2.1 Types where only some properties have `[ExcelField]` crash (medium)

`HasPropertyAttribute<ExcelFieldAttribute>()` returns `true` if **any** property has the
attribute. `BuildPropertyByOrdinalMap` then does
`x.GetCustomAttribute<ExcelFieldAttribute>()!` on every property, gets `null` for the
unattributed ones, and `OrderBy(x => x.Attrib.Order)` throws `NullReferenceException`
(`ExcelReader.cs:163-167`). This was already true before the refactor (`00309cd`).

**Fix:** either map only the attributed properties, or treat a missing attribute as
`ColumnName = property name, Order = -1`. Either way, fail with a clear message rather than an NRE.

### 2.2 Attribute column positions are not validated (medium)

- The `ExcelFieldAttribute` constructor accepts `Order = 0` (it only rejects `< 0`), but the
  reader treats `Order` as 1-based: `ordinal = attribute.Order - 1` gives `-1` (`ExcelReader.cs:185`).
- An `Order` greater than the sheet's `FieldCount` reads past the last column.
- Two properties with the same `Order` hit `map.Add` and fail with a generic "same key" error.

None of these exceptions are caught by `ReadValue`'s `InvalidCastException`/`FormatException` filter.

**Fix:** validate in `BuildPropertyByOrdinalMap` with messages that name the property. Consider
rejecting `Order == 0` in the attribute constructor.

### 2.3 Header matching is case-sensitive or not, depending on the path (low)

- With attributes: `Dictionary<string, int> ordinalByHeaderName = []` is case-sensitive (`:169`).
- Without attributes: `StringComparer.OrdinalIgnoreCase` (`:204`).

Duplicate header names silently keep the last one in the attribute path. Use one comparer
(`OrdinalIgnoreCase`) in both paths.

### 2.4 Blank or trailing header cells may fail to map (needs a test)

The baseline stopped reading headers at the first empty header cell. HEAD maps every ordinal up
to Sylvan's `FieldCount` and throws `No properties found by name ` (empty name) for any column it
cannot match (`:206-213`). If `FieldCount` includes a blank header column, or trailing
formatted-but-empty cells, files the baseline accepted will now fail. Add a test with a gap in
the header row and one with styled empty trailing cells.

### 2.5 Bad values are handled inconsistently (low)

`ReadValue` (`:280`) turns `InvalidCastException` and `FormatException` into the default value
silently. `OverflowException` (e.g. `3e10` into an `int` column) is not caught and ends the whole
enumeration. Pick one policy. Silent defaults also hide data loss; an option or callback for
conversion failures would make this visible to callers.

---

## 3. Writer behaviour and improvements

### 3.1 The writer ignores `ExcelFieldAttribute`

The reader uses `ColumnName` and `Order`; the writer always uses property names in declaration
order. Writing an attributed type and reading it back fails with `Column 'X' ... was not found`.
The baseline writer behaved the same, so this is an improvement to consider, not a regression.

### 3.2 `FormatIntegerValues` hides zeros

`"###,###,###,###"` (`ExcelWriter.cs:517-518`) shows `0` as an empty cell, and `long` is not
covered. `"#,##0"` fixes both.

### 3.3 Column-width estimates are a little off

- `ObserveHeader` always measures bold (`ColumnWidthAccumulator.cs:44`), even when `HeaderStyle`
  is null or not bold.
- `FormatValue` falls back to `value.ToString()`. For `double` this gives full-precision strings
  (`0.30000000000000004`), much wider than Excel's General format (about 11 characters).
- `bool` measures as `True`; Excel displays `TRUE`.

### 3.4 Newer types end up as text

`DateOnly` and `TimeOnly` (net8/net10) fall through to `Convert.ToString`, and `DateTimeOffset`
is written as invariant text (`ExcelValueMapper.cs:81-86`). `DateOnly` could be written as a real
date with the date number format.

---

## 4. Performance

| # | Where | Problem | Suggestion |
|---|---|---|---|
| P1 | `ExcelWriter.cs:47,188,228,283`; `ExcelReader.cs:118` | Name-based `TypeAccessor` lookup per cell, plus a new closure (`c => accessor[item!, …]`) per row | Build an array of typed getters/setters once per type; pass the item to `BuildRow` directly |
| P1 | _Won't fix._ The per-row closure is gone since the row-source refactor. The remaining per-cell `TypeAccessor` lookup (a string switch in FastMember's generated class) is negligible next to parsing, XML writing and zipping; revisit only with a profile showing otherwise. | | |
| P2 | _Reverted (won't fix)._ The per-column cache was implemented, then removed again: the saving was never measured, and the extra state in `ExcelStyleRegistry` was not worth it. Revisit only with a profile. | | |
| P2-orig | `ExcelWriter.BuildRow` | Every cell hashes a `(ExcelStyle?, string?, bool)` tuple that includes the record | Cache a `StyleId?[]` per column, keyed on the last `rowStyle` (it rarely changes) |
| P3 | _Won't fix._ Only non-string cells allocate, and a span path needs `#if` for net8+ plus a `MeasurePx(ReadOnlySpan<char>)` overload; the short-string skip needs a glyph-width bound kept in sync with `FontMetrics`. Revisit only with a profile of Exact mode. | | |
| P3-orig | `ColumnWidthAccumulator.FormatValue` | One string allocation per measured cell; in Exact mode that is every cell | On net8+ use `ISpanFormattable.TryFormat` into a stack buffer; skip strings too short to beat the current maximum |
| P4 | `ExcelWriter.WriteWithExactWidthsAsync`, `ExcelColsXmlRewriter` | Whole package is unzipped and rezipped; temp `FileStream` buffer is 4096 bytes | Write the temp file with SpreadCheetah's Fastest compression; use ~64 KB buffers. Exact output uses `Fastest` while other modes use SpreadCheetah's default, so file sizes differ |
| P5 | `ExcelReader.ReadValue` | Per-cell type checks: two LINQ `Contains`, `Nullable.GetUnderlyingType`, a chain of type tests; row loop iterates a `Dictionary<int, PropertyInfo>` | Build one converter delegate per column in `BuildPropertyByOrdinalMap`; use arrays |
| P6 | `ExcelReader.EnsureSeekableAsync` | Temp file opened with `FileOptions.Asynchronous`, then read synchronously by Sylvan (slower on Windows) | Drop the flag. Document that the "async" reader does synchronous reads on a seekable caller stream |

---

## 5. Code and packaging

- **`System.Linq.Async`** is used only for one `ToArrayAsync` (`ExcelReader.cs:35`). A short
  loop removes the dependency and avoids clashes with the async LINQ built into .NET 10.
- **Duplicated row loops:** `WriteToTempFileAsync`, `WriteWithoutMeasurementAsync`,
  `WriteWithSampleBufferAsync`, and the collection and `DataTable` overloads all repeat the same
  loop. A small shared row-source abstraction would remove most of it.
- **`ExcelWriterHelper`** now only holds the default type-format dictionary; fold it into
  `ExcelWriter`.

---

## Recommended order of work

1. Async-only destinations (1.1) and long hyperlinks (1.2) — both can send a truncated file to a client.
2. Reader validation (2.1, 2.2), with clear error messages instead of crashes.
3. Add a test for blank/trailing header cells (2.4) and decide on the conversion-failure policy (2.5).
4. P1 and P2 (writer hot path), then P5 (reader hot path).
5. The rest as time allows.
