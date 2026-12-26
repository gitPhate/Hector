# Hector.Excel: untyped async sheet (`ExcelAsyncSheet`) implementation plan

Status: ready to implement. Branch: `feature/excel-dynamic-sheet`.

## Context

The working tree already adds a sheet whose rows are `object?[]` and whose columns are only known at runtime
(`ExcelRowsSheet`, backed by the internal `AsyncRowsSource`). It exists so that `RemiraItalia-Jek` can stream a
stored-procedure result set straight from the database reader into the xlsx (see Jek's uncommitted
`ExcelReportsService.GenerateExcelAsync`).

Decisions already taken (do not reopen them):

1. **Name**: the public class becomes the non-generic `ExcelAsyncSheet`, next to `ExcelAsyncSheet<T>`
   (same idiom as `IEnumerable` / `IEnumerable<T>`: generic = typed, non-generic = untyped).
2. **No column definitions**: the constructor keeps `string[] columnNames`. No `ExcelColumn` record, no declared
   types or per-column formats. Number formats keep coming from the runtime type of each value through
   `ExcelWriterOptions.TypeFormatMap` (already implemented by `ExcelWriter.ResolveNumberFormat`).
3. **No other untyped sources**: no `object?[][]` sheet and no sync `IEnumerable<object?[]>` sheet. Materialised
   runtime-shaped data is already served by `ExcelDataTableSheet`.
4. **Single-sheet overload**: add one, like every other source has.
5. **Test layout**: follow the existing pattern (described in "Tests" below). There is no per-sheet-type test class,
   so `ExcelRowsSheetShould.cs` is deleted and its scenarios move into the existing classes.

Out of scope: the package version in `Hector.Excel.csproj` (stays `3.0.0`; release is handled separately),
and any change in the Jek repository.

Repository rules that apply: `CLAUDE.md` (wiki in the same change, tests must pass), `docs/dev/testing.md`
(naming, Arrange/Act/Assert comments, `[Theory]` for near-identical scenarios), `docs/dev/wiki-spec.md`.
C# style: explicit types instead of `var` (except LINQ results), arrays instead of `IReadOnlyList`/`IReadOnlyCollection`.

---

## 1. Production code

All files under `src/Hector.Excel/`.

### 1.1 `ExcelSheet.cs`

- Rename `ExcelRowsSheet` to `ExcelAsyncSheet`. Signature:

  ```csharp
  public sealed class ExcelAsyncSheet(string name, string[] columnNames, IAsyncEnumerable<object?[]> rows) : ExcelSheet(name, null)
  {
      internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateUntypedAsyncSource(columnNames, rows);
  }
  ```

  Keep it in the same file, directly after `ExcelAsyncSheet<T>` (move it up from the bottom).
- Keep the existing `<summary>`/`<remarks>` of the class, and add to the remarks that the writer turns each row into
  cells before asking for the next one, so the producer may reuse the same array for every row.
- `ExcelSheet` class summary: the list becomes
  `<see cref="ExcelArraySheet{T}"/>, <see cref="ExcelAsyncSheet{T}"/>, <see cref="ExcelAsyncSheet"/> or <see cref="ExcelDataTableSheet"/>`.
- `ExcelAsyncSheet<T>` summary: say it is the typed counterpart, e.g.
  "A worksheet filled from an async sequence of typed items, which is enumerated exactly once. For rows whose columns are only known at runtime use <see cref="ExcelAsyncSheet"/>."
- `PropertiesToExclude` summary: append "Always <c>null</c> for <see cref="ExcelAsyncSheet"/>, whose caller already shapes the rows."

### 1.2 `ExcelRowSource.cs`

- Rename `AsyncRowsSource` to `UntypedAsyncRowSource` (pairs with `AsyncRowSource<T>`). Body unchanged: it keeps the
  per-row length check that throws `InvalidOperationException("A row has {n} values but the sheet declares {m} columns.")`.

### 1.3 `ExcelWriter.cs`

- Rename `CreateRowsSource` to `CreateUntypedAsyncSource(string[] columnNames, IAsyncEnumerable<object?[]> rows)`.
  Place it right after `CreateAsyncSource<T>` (already the case).
- Add the single-sheet overload directly after the `IAsyncEnumerable<T>` overload (line ~37), with the same
  `<remarks>` about synchronous streams that every other overload carries:

  ```csharp
  public Task CreateExcelFileAsync(string sheetName, string[] columnNames, IAsyncEnumerable<object?[]> rows, Stream stream, CancellationToken ct = default) =>
      CreateExcelFileAsync([new ExcelAsyncSheet(sheetName, columnNames, rows)], stream, ct);
  ```

  There is no `propertiesToExclude` parameter (the caller shapes the rows). Overload resolution against the
  `T[]` and `IAsyncEnumerable<T>` overloads is unambiguous (the 3rd parameter is `IAsyncEnumerable<object?[]>`
  here vs `Stream` there); the full build in step 4 confirms it.

---

## 2. Tests

All files under `src/Hector.Tests/Excel/`.

### 2.1 The existing pattern (what to follow)

- Tests are organised by **behaviour**, not by sheet type. There is no `ExcelArraySheetShould`,
  `ExcelDataTableSheetShould`, etc.
- Where a behaviour depends on the source's own code path, the source kind is a **test parameter**:
  - `ExcelColumnWidthModesShould`: `RowSource` enum + `EverySource*` member data; `WriteAsync` switches on it.
  - `ExcelMultiSheetShould`: `SourceKind` enum for the single-sheet overloads; mixes every sheet kind in one workbook.
- Cell-level features (styles, hyperlinks, cell limits, sheet-name validation, number formats for typed
  columns...) go through `BuildRow`, which every source shares, so `ExcelWriterShould` tests them on **arrays only**.
- A source gets its **own** test in `ExcelWriterShould` only where its column/value extraction differs: e.g.
  `FormatObjectDeclaredDataTableColumnsByTheRuntimeTypeOfEachValue` (DataTable) and
  `RoundTripDataThroughTheStreamingApiAndTheReader` (typed async).
- Streaming guarantees (cancellation, single enumeration, flat memory) live in `ExcelWriterCancellationShould`
  and `ExcelIntegrationTests`, today only for the typed async source.

The untyped async source is a fourth source and a second *streaming* source, so it joins every place where the
source kind is a parameter, every streaming-guarantee test, and gets its own tests in `ExcelWriterShould` only for
what its extraction does differently (header from `columnNames`, runtime-type formats, `null`/`DBNull`, row-length
check, array reuse).

Use the new single-sheet overload (`CreateExcelFileAsync(sheetName, columnNames, rows, stream, ct)`) wherever the
test is single-sheet; use `new ExcelAsyncSheet(...)` only in multi-sheet tests. That way both public entry points
are exercised.

### 2.2 Delete `ExcelRowsSheetShould.cs`

Its three tests are replaced as follows:

| Old test | Replaced by |
|---|---|
| `WriteHeaderAndRowsWhateverTheAutoFitMode` | the `RowSource.UntypedStream` cases in `ExcelColumnWidthModesShould` (2.3) + `RoundTripDataThroughTheUntypedStreamingApiAndTheReader` (2.7) |
| `ApplyTheTypeFormatMapToTheRuntimeTypeOfEachValue` | `FormatUntypedRowsByTheRuntimeTypeOfEachValueAndWriteNullsAsEmptyCells` (2.7) |
| `RejectARowWhoseLengthDiffersFromTheColumns` | `RejectAnUntypedRowWhoseLengthDiffersFromTheColumns` (2.7) |

### 2.3 `ExcelColumnWidthModesShould.cs`

1. Enum (bottom of file): `public enum RowSource { Array, DataTable, Stream, UntypedStream }`. Update its summary to
   "The four kinds of row source, each with its own column-width code path."
2. `WriteAsync`: add

   ```csharp
   case RowSource.UntypedStream:
       await writer.CreateExcelFileAsync("Report", [nameof(WidthRow.ShortColumn), nameof(WidthRow.LongColumn)], ToUntypedRows(rows), output);
       break;
   ```

   and a helper next to `ToDataTable`:

   ```csharp
   static IAsyncEnumerable<object?[]> ToUntypedRows(WidthRow[] rows) =>
       rows.Select(row => new object?[] { row.ShortColumn, row.LongColumn }).ToAsyncEnumerable();
   ```

   (`ToAsyncEnumerable` is already used in this file for `RowSource.Stream`.)
3. Every `[MemberData(nameof(EverySource*))]` theory picks up the new value automatically. Check nothing else needs
   touching.
4. `MatchExactModeOnASheetNotLongerThanSampleRows` lists sources with `[InlineData]`: add
   `[InlineData(RowSource.UntypedStream, 3, 10)]` and `[InlineData(RowSource.UntypedStream, 3, 3)]`.

### 2.4 `ExcelMultiSheetShould.cs`

Add helpers next to `Stream(...)`:

```csharp
static readonly string[] WidthColumns = [nameof(WidthRow.ShortColumn), nameof(WidthRow.LongColumn)];

static async IAsyncEnumerable<object?[]> UntypedStream(string shortValue, string longValue)
{
    await Task.Yield();
    yield return [shortValue, longValue];
}

// A streamed sheet over WidthRow's two columns, typed or untyped
static ExcelSheet StreamedSheet(string name, string shortValue, string longValue, bool untyped) =>
    untyped
        ? new ExcelAsyncSheet(name, WidthColumns, UntypedStream(shortValue, longValue))
        : new ExcelAsyncSheet<WidthRow>(name, Stream(shortValue, longValue));
```

Changes per test:

| Test | Change |
|---|---|
| `WriteOneWorksheetPerSheetInTheGivenOrderWhateverTheSourceKind` | Add a 4th sheet `new ExcelAsyncSheet("Untyped", ["Team", "Total"], ...)` yielding one row `["gamma", 7]` (write a small local async iterator or reuse a generic helper). Assert the name order now ends with `"Untyped"`, header `(1,2) == "Total"`, `(2,1) == "gamma"`, `(2,2)` as int `== 7`. |
| `ApplyTheSameStyleOptionsToEverySheet` | Add a 3rd sheet `new ExcelAsyncSheet("Third", WidthColumns, UntypedStream("s", "l"))`. The existing loop asserts all sheets. |
| `SizeEachStreamedSheetFromItsOwnRows` | Add `bool untyped` parameter: `[InlineData(AutoFitMode.Sample, false)]`, `(Sample, true)`, `(Exact, false)`, `(Exact, true)`. Build both sheets with `StreamedSheet(..., untyped)`. |
| `LeaveEverySheetAtTheDefaultWidthWhenAutoFitIsOff` | Add a 3rd sheet `new ExcelAsyncSheet("Three", WidthColumns, UntypedStream(Wide, Wide))`. |
| `PatchOnlyTheStreamedSheetsWhenMixedWithMaterialisedOnesInExactMode` | Add `bool untyped`: 4 `[InlineData]` (`streamedFirst` × `untyped`). Build `streamed` with `StreamedSheet("Streamed", Wide, Narrow, untyped)`. |
| `KeepTheHyperlinkFormulasOfAStreamedSheetThatIsNotTheFirstInExactMode` | Becomes `[Theory]` with `[InlineData(false)]`/`[InlineData(true)]` for `untyped`; second sheet built with `StreamedSheet("Links", "https://www.remira.com/", Narrow, untyped)`. |
| `ApplyTheExplicitWidthsToEverySheetHavingThatColumn` | Add a 3rd sheet `new ExcelAsyncSheet("Three", WidthColumns, UntypedStream(Narrow, Narrow))` and assert its column 1 width too. |
| `WriteTheSingleSheetOverloadsAsOneSheetWorkbooks` | `SourceKind { Array, Async, DataTable, UntypedAsync }`, add `[InlineData(SourceKind.UntypedAsync)]`. The other kinds exclude `LongColumn`; the untyped overload has no exclusions, so call it with `["ShortColumn"]` and a one-row stream `["a"]` (comment: "the caller shapes untyped rows, so it simply does not pass LongColumn"). Turn the `_ =>` default arm into an explicit `SourceKind.DataTable =>` arm and add `SourceKind.UntypedAsync =>`; keep a final `_ => throw new ArgumentOutOfRangeException(nameof(kind))`. |

Leave unchanged: `ApplyEachSheetsOwnExclusionsToThatSheetOnly` (untyped sheets have no exclusions),
`KeepEachSheetsRowsApartWhenTheSameTypeIsWrittenTwice` (typed-specific), `SizeEachMaterialisedSheetFromItsOwnRowsInExactMode`,
and the four `Reject*` tests (sheet-level validation, independent of the source).

Update the comment above `SizeEachStreamedSheetFromItsOwnRows` ("Only async sheets are streamed...") so it reads
"Only async sheets, typed or untyped, are streamed...".

### 2.5 `ExcelWriterCancellationShould.cs`

Both theories gain a `bool untyped` parameter, covering 6 cases each (3 modes × typed/untyped). Use `[MemberData]`
returning the cross product, like `EverySourceAndMeasuredMode` in `ExcelColumnWidthModesShould`:

```csharp
public static IEnumerable<object[]> EveryModeAndSourceShape() =>
    from mode in new[] { AutoFitMode.None, AutoFitMode.Sample, AutoFitMode.Exact }
    from untyped in new[] { false, true }
    select new object[] { mode, untyped };
```

Inside each test add a second local iterator next to `Rows()`, with the same cancel-at-row-10 logic:

```csharp
async IAsyncEnumerable<object?[]> UntypedRows()
{
    for (int i = 0; i < 1_000; ++i)
    {
        if (i == 10)
        {
            cancellation.Cancel();
        }

        yield return [$"m{i}", new DateTime(2026, 1, 1), (decimal)i];
        await Task.Yield();
    }
}
```

- `StopWhenCancelledAndLeaveNoTempFileBehind`: when `untyped`, call
  `writer.CreateExcelFileAsync("Report", ["Member", "Date", "Hours"], UntypedRows(), output, cancellation.Token)`.
- `StopWhenCancelledDuringALaterSheetAndLeaveNoTempFileBehind`: the second sheet is
  `new ExcelAsyncSheet("Second", ["Member", "Date", "Hours"], UntypedRows())` when `untyped`.

### 2.6 `ExcelIntegrationTests.cs`

- `EnumerateAnAsyncDataSourceExactlyOnceEvenUnderExactAutoFit` → `[Theory]` with `[InlineData(false)]`/`[InlineData(true)]`
  for `untyped`. Untyped branch: `SingleUseAsyncEnumerable<object?[]>` over
  `rows.Select(r => new object?[] { r.Member, r.Date, r.Hours, r.Note }).ToArray()`, written with
  `writer.CreateExcelFileAsync("Report", ["Member", "Date", "Hours", "Note"], source, output)`.
- `KeepPeakLiveMemoryFlatWhenStreamingOneMillionRows` → `(AutoFitMode mode, bool untyped)`, 6 `[InlineData]`.
  Untyped branch:
  `writer.CreateExcelFileAsync("Report", ["Id", "Name", "Amount", "When"], GenerateMemoryRows(RowCount).Select(r => new object?[] { r.Id, r.Name, r.Amount, r.When }).ToAsyncEnumerable(), stream)`.
  The per-row array is short-lived garbage, so the same 32 MB cap applies; keep the existing `because:` and mention
  the shape in it if useful.

Leave the other tests in this file as they are (they are typed-array or mixed-workbook scenarios).

### 2.7 `ExcelWriterShould.cs`

Add these tests. Place each next to its typed/DataTable sibling.

1. **`FormatUntypedRowsByTheRuntimeTypeOfEachValueAndWriteNullsAsEmptyCells`**, right after
   `FormatObjectDeclaredPropertiesByTheRuntimeTypeOfEachValueAndTolerateNulls` (it mirrors that test):
   - `TypeFormatMap` with `DateTime → "dd/MM/yyyy"` and `decimal → "#,##0.00"`.
   - Columns `["Amount", "Day"]`, rows `[7.5m, new DateTime(2026, 3, 15)]`, `[null, "n/a"]`, `[DBNull.Value, DBNull.Value]`.
   - Assert: `(2,1)` format `"#,##0.00"`, `(2,2)` format `"dd/MM/yyyy"`, `(3,1)` empty, `(3,2)` text `"n/a"`,
     `(4,1)` and `(4,2)` empty (because: `DBNull` is written as an empty cell, as for a DataTable).
   - Use a small local `async IAsyncEnumerable<object?[]>` helper (or a class-level `static async IAsyncEnumerable<object?[]> UntypedRows(params object?[][] rows)`
     that does `await Task.Yield()` before each row, as the deleted `ExcelRowsSheetShould.Rows` did). One class-level
     helper is preferable since items 2–5 reuse it.
2. **`RoundTripDataThroughTheUntypedStreamingApiAndTheReader`**, right after `RoundTripDataThroughTheStreamingApiAndTheReader`:
   - Columns `["Member", "Date", "Hours", "Note"]`, rows from `SampleRows()` mapped to `object?[]` in that order.
   - Read back with `new ExcelReader().GetExcelWorksheetAsync<ReportRow>(...)` and assert
     `BeEquivalentTo(SampleRows(), o => o.WithStrictOrdering())`.
   - Before writing it, check `ReportRow` (shared test model) has exactly these four properties and no
     `ExcelFieldAttribute` renaming; adapt the column names to its header names if it does.
3. **`RejectAnUntypedRowWhoseLengthDiffersFromTheColumns`**, near `RejectACellLongerThanTheExcelLimit`:
   - `[Theory]` `[InlineData(1)]` `[InlineData(3)]` (shorter and longer than the 2 declared columns `["A", "B"]`).
   - Row: `Enumerable.Repeat<object?>("x", length).ToArray()`.
   - Assert `ThrowAsync<InvalidOperationException>().WithMessage($"*{length} values*2 columns*")`.
4. **`WriteOnlyTheGivenColumnNamesWhenAnUntypedSourceIsEmpty`**, right after `WriteOnlyTheHeaderWhenTheSourceIsEmpty`:
   - Columns `["Member", "Hours"]`, empty stream. Assert `(1,1) == "Member"`, `(1,2) == "Hours"`, last used row 1.
   - Rationale (comment in Arrange): for this source the header does not come from a type, so it must still be
     written when no row ever arrives.
5. **`WriteEveryRowWhenTheProducerReusesOneArrayForEveryRow`**, after item 2:
   - `[Theory]` over `AutoFitMode.None`, `Sample`, `Exact` (`Sample` buffers rows and `Exact` writes a temp file first,
     so both would show the bug if the writer kept a reference to the array instead of converting it).
   - Producer: one `object?[] buffer = new object?[2];` reassigned and yielded for rows `("a", 1)`, `("b", 2)`, `("c", 3)`.
   - Assert the three data rows read `a/1`, `b/2`, `c/3` (not three copies of the last row).

Do not make the other `ExcelWriterShould` tests per-source: they test `BuildRow`/options behaviour shared by every
source, and the existing sources are not repeated there either.

---

## 3. Wiki (`docs/wiki/`)

Follow `docs/dev/wiki-spec.md`.

### 3.1 `Base-Libraries/Excel/ExcelSheet.md`

- "Create one with one of its three sealed subclasses" → "four".
- `PropertiesToExclude` row: add "Always `null` for the untyped `ExcelAsyncSheet`."
- Subclasses table: insert after `ExcelAsyncSheet<T>`:
  `| ExcelAsyncSheet | ExcelAsyncSheet(string name, string[] columnNames, IAsyncEnumerable<object?[]> rows) | An async sequence of rows whose columns are only known at runtime (e.g. a stored-procedure result set), enumerated once. |`
- Example: add a third sheet, e.g. `new ExcelAsyncSheet("Raw", ["Id", "Amount"], GetRawRowsAsync())`, and extend the
  placeholder comment (`GetRawRowsAsync returns an IAsyncEnumerable<object?[]> placeholder`).
- Behaviour and gotchas, new bullets for the untyped sheet:
  - The header is `columnNames`; it is written even when no row arrives.
  - Each row must hold exactly one value per column, in the same order; otherwise the write throws
    `InvalidOperationException` when it reaches that row, after the earlier rows were already written to the stream.
  - Number formats come from the runtime type of each value through `ExcelWriterOptions.TypeFormatMap`;
    `null` and `DBNull` are written as empty cells.
  - The writer converts each row before asking for the next one, so the producer may reuse one array.
  - The existing "An async sheet cannot be reused" bullet: make it say "An async sheet, typed or untyped, ...".

### 3.2 `Base-Libraries/Excel/ExcelWriter.md`

- Members table: add a row after the `IAsyncEnumerable<T>` overload:
  `| CreateExcelFileAsync | Task CreateExcelFileAsync(string sheetName, string[] columnNames, IAsyncEnumerable<object?[]> rows, Stream stream, CancellationToken ct = default) | Streams rows whose columns are only known at runtime. |`
- If the page has gotchas on streaming / `AutoFitMode.Exact` temp file, make sure they say "async sources" (both).

### 3.3 `Base-Libraries/Excel.md`

- Line ~27: `ExcelSheet` row lists `ExcelArraySheet<T>`, `ExcelAsyncSheet<T>`, `ExcelAsyncSheet`, `ExcelDataTableSheet`.
- Add a short usage scenario (under Usage, after the multi-sheet one) "Streaming rows with a runtime shape": a
  `DbDataReader`-style loop producing `object?[]` plus `CreateExcelFileAsync(sheetName, columnNames, rows, stream)`,
  with the synchronous-stream caveat already documented for the other overloads.
- The "Writer (`CreateExcelFileAsync` with `IAsyncEnumerable<T>`)" section (line ~252): mention it applies to the
  untyped overload too.

### 3.4 `Migration-Guide.md`

- In the Hector.Excel "In progress, may still change" note (line ~295), add `ExcelAsyncSheet` (untyped) and the
  `CreateExcelFileAsync(string, string[], IAsyncEnumerable<object?[]>, ...)` overload to the list of new API.

Search the whole `docs/wiki/` for `ExcelRowsSheet` afterwards: there must be no match (there is none today).

---

## 4. Verification

1. `dotnet build src/Hector.slnx` — no new warnings in `Hector.Excel` (it has XML docs; check every
   `<see cref>` resolves, in particular `ExcelAsyncSheet` vs `ExcelAsyncSheet{T}`).
2. `dotnet test src/Hector.Tests` — all green. `ExcelIntegrationTests.KeepPeakLiveMemoryFlat...` is slow
   (1M rows × 6 cases now); that is expected.
3. `grep -rn "ExcelRowsSheet\|AsyncRowsSource\|CreateRowsSource" src docs` — no matches.
4. Report test counts before/after and any test that had to be adapted beyond this plan.

Do not commit; leave the changes in the working tree for review.
