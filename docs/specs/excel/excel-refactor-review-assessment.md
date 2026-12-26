# Excel refactor — assessment of the external review

**Date:** 2026-09-17
**Branch:** `feature/excel-refactor`
**Baseline compared against:** `00309cd` (last commit before the refactor)
**Subject:** triage of an external review of the EPPlus → SpreadCheetah/Sylvan rewrite of `Hector.Excel`

Every claim below was checked against the code at HEAD and at `00309cd`. Findings are grouped by
what should actually happen to them, not by the order the original review listed them in.

---

## 1. Confirmed — fix these

### 1.1 `AutoFitMode.Exact` buffers the whole worksheet in memory (high)

`ExcelColsXmlRewriter.CopyWithColsInjectedAsync` (`src/Hector.Excel/ExcelColsXmlRewriter.cs`)
reads the worksheet part with `ReadToEndAsync()`, builds a second string via `Substring + concat`,
then allocates a third copy with `Encoding.UTF8.GetBytes`:

```csharp
xml = await reader.ReadToEndAsync();
string patched = xml.Substring(0, index) + colsXml + xml.Substring(index);
byte[] bytes = Encoding.UTF8.GetBytes(patched);
```

Peak heap is roughly **5x the uncompressed worksheet XML size** (UTF-16 string, patched UTF-16
string, UTF-8 byte array). A 1M-row export whose `sheet1.xml` is ~300 MB uncompressed puts ~1.5 GB
live on the heap at once. This defeats the entire point of the temp-file approach, which exists
specifically so `Exact` mode does not need the rows in memory.

**Fix:** stream the splice. Scan the entry stream for the `<sheetData` marker in fixed-size chunks,
copy the bytes before it straight through, write the `<cols>` fragment, then copy the remainder with
`CopyToAsync`. Memory becomes O(chunk size).

### 1.2 `ExcelColsXmlRewriter` cannot handle an empty worksheet (medium)

The same class matches the literal string `"<sheetData>"`. A worksheet written with
`CreateHeaderRow = false` and zero data rows can serialize as `<sheetData />`, in which case the
rewriter throws:

> `InvalidOperationException: Could not find '<sheetData>' in the worksheet XML to inject column widths before.`

There is **no empty-dataset test** anywhere in `src/Hector.Tests/Excel/`, so nothing
catches this today.

**Fix:** match on `<sheetData` (no closing angle bracket) and handle the self-closing form. Natural
to do in the same pass as 1.1. Add a test for empty data across each `AutoFitMode`.

### 1.3 Failed input staging leaks the temporary stream (medium)

`ExcelReader.EnsureSeekable` / `EnsureSeekableAsync` (`src/Hector.Excel/ExcelReader.cs`)
construct the temp `FileStream` and then copy into it outside any `try`:

```csharp
FileStream tempFileStream = new(tempFilePath, ..., FileOptions.DeleteOnClose);
await stream.CopyToAsync(tempFileStream, 81920, ct);   // throws -> handle never disposed
tempFileStream.Position = 0;
```

If the copy throws or is cancelled, the caller's `try/finally` has not been entered yet, so the
handle and the backing file survive until finalization.

**Fix:** wrap the copy in `try/catch`, dispose the temp stream, rethrow. Two lines, both overloads.

### 1.4 Excel date serials stored as text no longer convert (medium)

Baseline (`00309cd`, `ExcelReader.TryCastCellValue`) stringified the cell and tried a numeric parse
before anything else, so a **text** cell containing `"46096"` became a `DateTime`:

```csharp
string? strCellValue = cellValue?.ToString();
double? oADateValue = strCellValue.ToNumber<double>();
if (oADateValue.HasValue) { return DateTime.FromOADate(oADateValue.Value); }
```

HEAD applies `FromOADate` only when the cell's `ExcelDataType` is `Numeric`. A text `"46096"` now
falls through to `ConvertTo(typeof(DateTime))`, throws `FormatException`, and is swallowed into
`propertyType.GetDefaultValue()`. Narrow, but it fails **silently** — which is the bad kind.

**Fix:** when the target is a date type and the cell is text, attempt a `double` parse and
`FromOADate` before falling through to `ConvertTo`.

### 1.5 `object`-typed columns lose runtime number formatting (medium)

Baseline picked the format from the **runtime** type (`ExcelSheet.WriteRow`:
`Type valueType = value?.GetType() ?? _nullType`). HEAD precomputes formats per column from the
**declared** type (`ExcelWriter.PrepareColumns` / `PrepareDataTableColumns` via
`ExcelValueMapper.GetNumberFormat`).

The per-column precompute is the right design and is correct for every concretely typed column,
including `Nullable<T>` (handled by the unwrapping fallback). It only diverges for columns declared
`object` — a `DataColumn` with `DataType = typeof(object)` holding decimals or dates, or an
`object`-declared property. Those lose their numeric/date format.

**Fix (only if this matters for real callers):** keep the precomputed array, and fall back to a
per-cell lookup on `value.GetType()` when the declared type is `object`.

### 1.6 The memory test does not test what it claims

`src/Hector.Tests/Excel/ExcelIntegrationTests.cs` measures `GC.GetTotalMemory(true)`
before and after the write, with full collections on both sides. That is **retained** memory, not
**peak** memory. Whole-file buffering — exactly the 1.1 failure mode — passes it trivially, because
the buffer is garbage by the time the measurement is taken. `AutoFitMode.Exact` is not covered by
the test at all.

**Fix:** sample `GC.GetTotalMemory(forceFullCollection: false)` (or the process working set) from a
background poller for the duration of the write and assert on the maximum, and add `Exact` to the
covered modes.

---

## 2. Reported, but overstated or wrong

### 2.1 "Hyperlinks override row-style font choices" — not a regression

`ExcelStyleRegistry.BuildStyle` forces blue + single underline on hyperlink cells and ignores
`ExcelStyle.FontColor`. The baseline did **exactly the same thing** via a named style:

```csharp
namedStyle.Style.Font.UnderLine = true;
namedStyle.Style.Font.Color.SetColor(Color.Blue);
...
excelCell.StyleName = HyperLinkNamedStyle;   // replaces the cell's style outright
```

Behavioural parity. No action.

### 2.2 "New limit of 256 distinct style combinations" — misframed

256 is our own tripwire in `ExcelStyleRegistry`, not a format constraint; SpreadCheetah and Excel
allow on the order of 64k cell formats. Framing it as a lost capability is wrong.

The real concern is different and worth noting: `GetOrAdd` **throws mid-write**, after rows have
already been flushed to the caller's stream, leaving a truncated file. If we keep the guard,
consider failing earlier or degrading (drop the style) instead of throwing at row 300.

### 2.3 "Row styles cannot clear header bold/italic/underline (boolean OR merge)" — true, irrelevant

`MergeHeaderAndRowStyle` ORs the boolean flags. This affects **row 1 only** — the merge of
`HeaderStyle` with `RowStyle(1)`. Technically accurate, practically a non-issue.

### 2.4 "Styling parity is incomplete" — accurate, but the trade is deliberate

Correct as a statement of fact: the baseline's `Action<OfficeOpenXml.Style.ExcelStyle>` callbacks
exposed the full EPPlus style object (borders, alignment, wrapping, font family/size, number
formats). The new `ExcelStyle` record exposes five properties.

That is the cost of not having EPPlus in the dependency graph. It is a deliberate trade, not a
defect. If a concrete caller needs borders or alignment, add those properties to `ExcelStyle`
individually rather than re-exposing a vendor type.

### 2.5 "Native auto-fit: No" — unfair baseline

XLSX has **no native auto-fit**. Excel computes column widths at render time; no writer library can
invoke it. The baseline was equally custom and approximate, and worse: it measured with GDI+ via
`Graphics.FromHwnd(IntPtr.Zero)`, with a magic constant and this comment —

> `// the measured width is always 7.76 times greater than it should be`
> `sheet.Column(i).Width = (stringSize.Width / 5.8f);`

— which is Windows-only and a deployment hazard on Linux. Grading the rewrite down against a
capability that never existed is not meaningful, and the review gives no credit for removing the
`System.Drawing.Common` dependency.

### 2.6 "Multiple-sheet writing: Missing" — accurate, scope unknown from here

Correct: every public writer entry point calls `Spreadsheet.CreateNewAsync` and `FinishAsync`, so
one call produces one sheet. This was deliberate (`7fe86c9 Delete Excel push API
(ExcelFile/ExcelSheet/ExcelWriter.Open)`).

Blast radius inside this repo is **zero** — nothing outside `Hector.Excel` and its test projects
references `ExcelWriter`, `ExcelFile`, or `CreateExcelSheet`. Whether this is a defect depends
entirely on external consumers, which the review could not see and which we should check before
deciding to restore a multi-sheet API.

---

## 3. Accepted deliberate breaks

Listed for the record; no action proposed.

- Sync `Stream` reader overloads removed (superseded by the async `Stream` overloads).
- EPPlus `ExcelWorksheet` reader overloads removed (the vendor type is gone).
- `ExcelCell` and the public cell-matrix helpers removed (unused).
- `HeaderMode.IgnoreHeader` removed — this shifts `SkipHeader`'s numeric value from 3 to 2, which
  only matters if the enum was persisted or serialized numerically anywhere.
- Hyperlinks are written as `Formula.Hyperlink` rather than relationship hyperlinks.
- `AutoFitMode` defaults: `Sample` inspects the first 1,000 rows, `MaxWidth` defaults to 60, and
  `Exact` means "measure every row" (not "match Excel's rendering"). Non-ASCII glyphs use fallback
  metrics, and data-row bold is not accounted for in measurement.

## 4. Capabilities gained

- Sheet selection by name or index, and enumerating sheet names.
- True streaming reads via `EnumerateExcelWorksheet*`.
- Streaming writes with bounded sampling over `IAsyncEnumerable<T>`.
- Cross-platform: no `System.Drawing.Common`, no GDI+.

---

## Recommended order of work

1. Stream the `<cols>` splice in `ExcelColsXmlRewriter` (1.1) and handle `<sheetData />` (1.2) in
   the same change.
2. Dispose the temp stream on a failed copy in `ExcelReader.EnsureSeekable*` (1.3).
3. Rework the memory test to assert on peak, and cover `Exact` (1.6).
4. Restore text-serial date conversion in the reader (1.4).
5. Decide whether `object`-typed columns matter (1.5); implement the per-cell fallback only if so.
6. Separately, confirm with external consumers whether multi-sheet writing (2.6) needs a
   replacement API before HEAD ships.
