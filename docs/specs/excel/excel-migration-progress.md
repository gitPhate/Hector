# Hector.Excel 3.0.0 migration — progress & handoff

Working branch: **`feature/excel-refactor`** (created off `master`; `master` itself was reset back to
`origin/master` after the branch was cut, so **all migration work lives only on this branch**).

Source docs (read these first if context is lost):
- [`excel-streaming-library-research.md`](./excel-streaming-library-research.md) — evaluation/rationale
- [`excel-implementation-guide.md`](./excel-implementation-guide.md) — the spec. Where this
  progress doc and the guide disagree, prefer this progress doc for anything already implemented (a few guide
  details turned out to be wrong or were deliberately changed during grilling — see "Corrections" below).

## How this migration is being run — READ THIS FIRST

1. **`grill-list`** drives the whole thing: work the 14-point checklist below one point at a time, in order.
2. **Before implementing each point, invoke the `grilling` skill on it.** Grill *every* real decision, not just
   ones that look architectural — small things (commit granularity, fallback behavior for an edge case, which of
   two equally-short implementations to pick) get asked too. This bar was set explicitly after the user pushed
   back on point 4, where several real decisions (deleting dead code, `AutoFitMode.Explicit` fallback behavior,
   null-row handling) were made silently instead of surfaced. Do not repeat that mistake.
3. After implementing a point: **stop and report, wait for explicit confirmation, then commit** — never commit
   without the user saying to continue. Commit messages are single-line, no body, **no AI attribution** (the
   user's global `CLAUDE.md` says not to add the co-authored-by disclaimer for git commits; the session-level
   attribution reminder about `Co-Authored-By: Claude ...` is overridden by that instruction for this user).
4. **Split commits by concern**, not by checklist point, when a point touches unrelated things — e.g. point 4
   landed as two commits ("remove dead EPPlus autofit/colorrows code" + "add the new writer overload") because
   dead-code removal and new-feature-addition review better separately. This precedent should continue.
5. **Verify each point compiles**: as of the end of point 10, `Hector.Excel` builds **clean** (no expected-error
   list needed anymore) on all three TFMs — `netstandard2.0`, `net8.0`, `net10.0`:
   ```
   dotnet build Hector.Excel/Hector.Excel.csproj -f <tfm>
   ```
   Since point 10 also made the whole `Hector.Tests` project buildable again for the first time since point 1
   (it was blocked by `ExcelReader.cs`'s EPPlus errors), **prefer running the real test suite** over a filtered
   build check from here on:
   ```
   dotnet test src/Hector.Tests -f net10.0
   ```
   This is a strictly better signal than the old grep-for-expected-errors approach used through points 1–9 (kept
   below for history) — it catches real regressions in already-existing tests, which is exactly how point 10
   surfaced two unrelated latent bugs (see "Corrections" below): the test project's own missing EPPlus reference,
   and a hyperlink-test assertion that was checking the wrong OOXML mechanism. Both had been silently broken
   since much earlier points, invisible only because the suite couldn't build until now.
6. **For anything intricate enough to want a real smoke test** where the production suite still can't build
   (points 1–9's situation): it's fine to temporarily stub the still-broken file(s) so the assembly builds, run
   an isolated throwaway console project (outside the repo, e.g. under a temp dir) that references
   `Hector.Excel.csproj` directly, verify behavior, then `git checkout -- <the stubbed file>` to restore it
   exactly — confirm with `git status` that only the intended files remain changed afterward. Never commit a
   stub. (Examples: point 8's temp-file/re-zip, point 9's `IAsyncEnumerable` streaming-write path verified via
   EPPlus directly since the reader was still stubbed at that point.)
7. **Facts, not guesses, about SpreadCheetah/Sylvan**: several guide claims turned out to be wrong or
   underspecified when checked against the real source on GitHub (`sveinungf/spreadcheetah` for the writer,
   `MarkPflug/Sylvan.Data.Excel` for the reader — both default branch `main`; fetch via
   `gh api repos/<owner>/<repo>/contents/<path> -H "Accept: application/vnd.github.raw"`, or list the tree via
   `gh api "repos/<owner>/<repo>/git/trees/main?recursive=1"`). Point 10 did this for Sylvan's sync/schema/sheet
   API (see "What exists" above for the specific findings — several materially changed the implementation, e.g.
   the schema-driven header handling and the lack of any index-based sheet-open API) and for `CreateAsync`'s
   `netstandard2.0` absence, which point 11 depends on. Point 11 should still re-check anything about the actual
   async temp-file mechanics it ends up needing that isn't already covered by point 10's findings.

## Completed so far (points 1–11, commits oldest→newest on `feature/excel-refactor`)

```
2f9c3ef Swap EPPlus/System.Drawing.Common for SpreadCheetah/Sylvan.Data.Excel in Hector.Excel
41ae2fb Replace EPPlus-typed ExcelWriterOptions with Hector-owned style/auto-fit API skeleton
454e407 Add value mapping and style-registration cache for the SpreadCheetah writer
a01c39d Add Carlito-derived font metrics table and column-width accumulator          [point 7, done early]
b9bd998 Remove dead GDI+/EPPlus auto-fit and row-coloring code from ExcelWriterHelper
eddbfb5 Add SpreadCheetah-based CreateExcelFileAsync overload for materialised collections
615f38e Add streaming CreateExcelFileAsync overload with bounded sample-buffer auto-fit
266d330 Add SpreadCheetah-based CreateExcelFileAsync(DataTable) overload
31f8700 Implement AutoFitMode.Exact for the streaming writer via temp-file + re-zip
0fcb0f4 Delete Excel push API (ExcelFile/ExcelSheet/ExcelWriter.Open) and dead cell-matrix helpers
5c0887b Rewrite push-API round-trip test onto the async-enumerable streaming overload
2e1e6bb Rewrite ExcelReader sync overloads over Sylvan.Data.Excel; delete HeaderMode.IgnoreHeader, add SkipHeader
2e28888 Add EPPlus back as a test-only dependency for independent Excel fixture verification
b7c4b2d Fix hyperlink test assertion to match the formula-based hyperlink writer, not EPPlus's relationship-hyperlink model
5d706b6 Add Stream-based async reader overloads via temp-file copy for non-seekable streams   [point 11]
cb7988a Remove sync Stream reader overloads now covered by the async Stream overloads         [point 11]
```

### What exists in `src/Hector.Excel/` right now

- **`DTOs.cs`** — `ExcelWriterOptions` (new shape: `HeaderStyle`/`RowStyle` as `ExcelStyle?`/`Func<int, ExcelStyle?>?`,
  plus `ColumnWidths`, `DetectHyperlinks`, `Subject`), `ExcelStyle` record, `ExcelColor.FromHex` (manual hex parse,
  no `ColorTranslator`), `ColumnWidthOptions`, `AutoFitMode` enum. `ExcelCell`, `ExcelFieldAttribute` untouched.
  `HeaderMode` (point 10): `IgnoreHeader` **deleted** (was behaviourally identical to `NoHeader` — a bug);
  `SkipHeader` **implemented** (header row physically present and skipped, but never consulted for mapping — data
  maps by declared property order starting row 2, same order-resolution rules as `NoHeader`). Three values remain:
  `HasHeader`, `NoHeader`, `SkipHeader`.
- **`ExcelValueMapper.cs`** — `ToCell` (value→`Cell` switch: `short`/`byte`/`sbyte`→`int`, **`uint`→`long`**
  (guide said `int`, that's a bug — verified `uint.MaxValue` overflows `int`), `ulong`→`decimal`, `enum`/`Guid`/
  `TimeSpan`/`DateTimeOffset`/`char`→invariant text, `null`/`DBNull`→empty), `GetNumberFormat` (declared-type
  lookup with `Nullable<T>`-underlying-type fallback), `TryGetHyperlink`/`ToHyperlinkCell` (hyperlink cell passes
  the display text as the formula's **cached value**, not just the formula text — needed so a reader sees real
  text, not blank; the guide's own code sample omitted this).
- **`ExcelStyleRegistry.cs`** — per-`Spreadsheet` cache keyed on **3-tuple** `(ExcelStyle? RowStyle, string?
  NumberFormat, bool IsHyperlink)` — guide's literal text says 2-tuple, deliberately expanded to 3 so a hyperlink
  on a banded row can get one `StyleId` combining both effects. Hyperlink forces `FontColor`=blue/`Underline`
  regardless of `RowStyle`'s own font settings, but still inherits `RowStyle`'s `BackgroundColor`/`Bold`/`Italic`.
  256-entry cap → `InvalidOperationException` naming `RowStyle` as the likely cause (SpreadCheetah itself has
  **no** built-in style cap — verified from source — so this guard is Hector's own invented policy, not
  something the library gives for free).
- **`FontMetrics.cs`** — 95-value pixel-width table (chars `0x20`–`0x7E`), generated via `fontTools` (Python) from
  `google/fonts`' official `ofl/carlito/Carlito-Regular.ttf` (SIL OFL 1.1), `unitsPerEm=2048`,
  `px = advance/unitsPerEm × 11 × 96/72`. Only the derived numbers are checked in — the font file itself was
  downloaded to a temp dir, used to generate the table, and deleted; never committed.
- **`ColumnWidthAccumulator.cs`** — `Observe`/`Build` (MS-OI29500 width formula, `MinWidth`/`MaxWidth` clamp,
  per-column-name `ColumnWidths` override bypasses measurement+clamp entirely) plus **`ResolveWidths`** (added in
  point 8: returns the raw `double[]` widths, since SpreadCheetah's `WorksheetOptions` column dictionary is
  `internal` — there is no way to read widths back out of a built `WorksheetOptions`, so `AutoFitMode.Exact`
  needs the raw numbers directly to hand-write its own `<cols>` XML).
- **`ExcelColsXmlRewriter.cs`** (point 8) — hand-written minimal `<cols>` serializer (width + `customWidth` only —
  SpreadCheetah's real column-XML writer, `WorksheetColumnXmlPart`, is `internal`/file-scoped and inaccessible
  from outside the package) plus the re-zip loop: finds the worksheet entry by **pattern**
  (`xl/worksheets/*.xml`, not hardcoded `sheet1.xml`, in case a future multi-sheet writer changes numbering),
  copies every other zip entry through unchanged (inflate+deflate, `CompressionLevel.Fastest`), splices the
  `<cols>` block into the worksheet entry's text right before the literal `<sheetData>` marker (verified via
  SpreadCheetah source that this is always written as a plain, never-self-closing open tag). Reads the whole
  worksheet XML part into memory to do the splice — a deliberate, disclosed non-flat-memory trade-off, since
  `AutoFitMode.Exact` is already an opt-in escape hatch that accepts the extra inflate+deflate pass.
- **`ExcelWriter.cs`** — three public overloads done:
  - `CreateExcelFileAsync<T>(string, IReadOnlyCollection<T>, Stream, string[]?, CancellationToken)` — two-pass
    exact auto-fit (measure everything, then write).
  - `CreateExcelFileAsync<T>(string, IAsyncEnumerable<T>, Stream, string[]?, CancellationToken)` — `None`/
    `Explicit` skip buffering entirely and stream straight through; `Auto`/`Sample` use a bounded `List<Cell[]>`
    buffer (`SampleRows`, default 1000) with one shared flush path (`StartAsync` local function) used both when
    the buffer fills and once at the end if it never did; `Exact` does the temp-file + re-zip (point 8).
  - `CreateExcelFileAsync(string, DataTable, Stream, string[]?, CancellationToken)` — same two-pass shape as the
    `IReadOnlyCollection<T>` overload, values via `row[columns[c]]` (`DataColumn` object, not name string).
  - Shared private helpers used across all three: `PrepareColumns<T>`/`PrepareDataTableColumns` (property/column
    enumeration + per-column `numberFormats` cache, computed **once per column**, not per cell — an efficiency
    fix applied retroactively after being caught doing it per-cell-per-pass originally), `WriteHeaderIfNeededAsync`,
    `BuildRow` (generalized to take a `Func<int, object?> getValue` delegate so **one** implementation serves all
    three overloads — deliberately unified after being called out for not doing this from the start; the
    ~5-line measurement loops stayed duplicated per-overload since they're too simple to be worth an
    abstraction), `ApplyAutoFilter`, `ApplyExplicitColumnWidths`, `MergeHeaderAndRowStyle` (header row's style =
    OR-merge of `HeaderStyle` and `RowStyle(1)`: `BackgroundColor`/`FontColor` take `RowStyle`'s value if set else
    `HeaderStyle`'s, `Bold`/`Italic`/`Underline` are OR'd — matches today's actual EPPlus behavior where a bold
    colored header stays that way even when a banding `RowStyle` also fires on row 1), `BuildTypeFormatMap`,
    `BuildSpreadCheetahOptions` (wires `Author`/`Title`/`Subject` into `SpreadCheetahOptions.DocumentProperties`),
    `ColumnLetter` (1-based column number → `A`, `B`, ..., `AA`, ... for the auto-filter range string).
  - `CreateExcelFileAsync(string, DataTable, ...)` is the only remaining `DataTable` overload; `Open(Stream)`
    (the old `ExcelFile`-returning push-API method) is **deleted** (point 9).
- **`ExcelWriterHelper.cs`** — trimmed further in point 9: `CreateExcelCellMatrix`/`CreateExcelCellRow` (all
  overloads, `T[]` and `DataTable` variants) **deleted** — their only remaining callers (`ExcelSheet.cs`) were
  deleted in the same point. Only `TypeFormatMap` (static defaults dict) remains. `ExcelCell` (in `DTOs.cs`) is
  now unreferenced anywhere except its own declaration — kept as-is, its `internal` visibility change is still
  point 12's job, don't jump ahead of that.
- **`ExcelFile.cs`, `ExcelSheet.cs`** — **deleted** (point 9), along with `ExcelWriter.Open`.
- **`ExcelReader.cs`** (point 10) — fully rewritten over `Sylvan.Data.Excel`, sync overloads only (async is point
  11). `GetExcelWorksheet<T>`/`EnumerateExcelWorksheet<T>` gained `sheetIndex`/`sheetName` params; the
  `ExcelWorksheet`-typed overload is gone (forced — EPPlus doesn't exist in this project anymore, so it literally
  couldn't compile once this file was touched; point 12's mention of removing it has nothing left to do). New
  `GetSheetNames(string|Stream)`. Structure: a private `EnumerateRows<T>` core routine runs against an
  already-`Create`d `ExcelDataReader` — point 11's async overloads will copy the incoming stream to a seekable
  temp file, sniff/`Create` a reader the same way, then call straight into this core routine, no separate mapping
  logic. Key implementation facts (none of this is in the guide, all verified against Sylvan's real source):
  - **Header/order mapping is schema-driven, not manual row-skipping.** `ExcelDataReaderOptions.Schema` accepts
    an `IExcelSchemaProvider`; Sylvan's own `ExcelSchema.Dynamic` (typeof(object) columns, headers present) vs.
    `ExcelSchema.DynamicNoHeaders` (typeof(object), no headers) already make the reader itself skip row 1 (or
    not) and populate `GetName(i)` (or not) — confirmed by reading `LoadSchema()`'s source. `HasHeader` and
    `SkipHeader` both use `ExcelSchema.Dynamic` (row 1 consumed either way); they differ only in Hector's own
    downstream mapping choice (by `GetName(i)` vs. by declared property order). `NoHeader` uses
    `ExcelSchema.DynamicNoHeaders`. The typeof(object) column type is what makes `GetValue(ordinal)` return
    properly-typed values (int/long/double/DateTime/bool/string/DBNull) instead of Sylvan's *actual* default
    schema (`ExcelSchema.Default`), which types every column as `string` — easy to get wrong, not mentioned
    anywhere in the guide.
  - **No public index-based sheet-open API exists.** Only `TryOpenWorksheet(string name)` (name-based) and
    `NextResult()` (DbDataReader-style, advances one sheet). The constructor already calls `NextResult()` once
    internally to open sheet 0. `sheetIndex` is implemented as calling `NextResult()` that many times after
    construction, with bounds validated upfront against `WorksheetCount`.
  - **`ReadHiddenWorksheets` defaults to `false`** in Sylvan (skips hidden sheets) — forced to `true` for parity,
    since today's EPPlus-based reader has no concept of sheet visibility at all.
  - **`Create(string, options?)` / `Create(Stream, ExcelWorkbookType, options?)` really are the only two sync
    entry points** — confirmed against source, no `Create(Stream)` overload exists.
  - **`CreateAsync` is genuinely absent on `netstandard2.0`**, not just discouraged — it's compiled out entirely
    behind an `ASYNC` symbol Sylvan only defines for `netstandard2.1`/`net6.0`/`net8.0` (verified via Sylvan's own
    csproj). Confirms point 11's premise outright; `Hector.Excel` also targets `net8.0` in addition to
    `netstandard2.0`/`net10.0` (a third TFM the process notes above hadn't been mentioning).
  - **Non-seekable `Stream` overloads** copy synchronously to a temp file (`FileOptions.DeleteOnClose`) before
    sniffing/`Create` — needed because format sniffing requires peeking then rewinding to byte 0, and Sylvan's
    own `.xls`/OLE2 path hard-requires seek with no internal fallback (unlike `.xlsx`'s `ZipArchive`, which
    silently buffers non-seekable input into an unbounded in-memory array on its own — exactly the risk a temp
    file avoids).
  - **Format sniffing**: zip magic (`50 4B 03 04`) → peek for a `xl/workbook.bin` zip entry to distinguish
    `.xlsb` (`ExcelWorkbookType.ExcelBinary`) from `.xlsx`/`.xlsm` (`ExcelWorkbookType.ExcelXml`); full 8-byte
    OLE2/CFB magic (`D0 CF 11 E0 A1 B1 1A E1`) → `.xls`. File-path overloads skip sniffing entirely — `Create(string, options)` resolves type from the extension internally.
  - **Row termination**: `while (reader.Read()) { if (RowFieldCount == 0) break; ... }` — `Read()` itself only
    auto-skips *trailing* empty rows (`IgnoreEmptyTrailingRows = true`, the default); a blank row with more data
    after it still comes back with `RowFieldCount == 0`, which is the explicit check that stops mapping there.
  - **Value reading**: `IsDBNull` first (empty cell → property-type default); if the target property is
    `DateTime`/`DateTime?` and `GetExcelDataType` is `Numeric` (not already `DateTime`), rescue via
    `DateTime.FromOADate(GetDouble(...))`; otherwise `GetValue(ordinal).ConvertTo(propertyType)`, catching only
    `InvalidCastException` — same failure contract as the legacy `TryCastCellValue`.
  - **Attribute-based ordering, error message**: unresolved `[ExcelField]` order under `SkipHeader` throws the
    same `NotSupportedException` as `NoHeader` (header content is never consulted for mapping in that mode); a
    named column declared by an attribute but missing from the file throws
    `"Column '<name>' declared by property '<prop>' was not found in the worksheet"` (the guide's fix, now live).

### Corrections found and made during grilling (don't re-derive these, they're settled)

- `uint` widens to `long`, not `int` (guide's value-mapping table bug — `uint.MaxValue` overflows `int`).
- SpreadCheetah has **no built-in cap** on distinct styles — the guide's claim that "SpreadCheetah caps the
  number of styles" doesn't hold up against the source; the 256-entry guard in `ExcelStyleRegistry` is entirely
  Hector's own invented policy.
- Hyperlink cells need the display text passed as the formula's **cached value**
  (`new Cell(Formula.Hyperlink(uri, text), text, styleId)`), not just as the formula's friendly name — the
  guide's inline code sample only showed the 2-arg form, which would leave the cell with no cached display text
  for a reader.
- The style cache key is a **3-tuple** including `IsHyperlink`, not the guide's literal 2-tuple
  `(RowStyle, NumberFormat)` — needed so hyperlink-on-banded-row cells get one `StyleId` combining both.
- `ExcelWriterShould.cs` (existing test file) **did** call the push API (`writer.Open(...)`,
  `file.CreateExcelSheet<T>(...)`) at the time of writing — the guide's claim "no caller uses it" was checked and
  found false for this repo's own test suite. A fresh repo-wide grep at point 9 confirmed it was still the only
  caller. Its one push-API test (`RoundTripDataThroughTheStreamingApiAndTheReader`) was rewritten onto
  `CreateExcelFileAsync<T>(string, IAsyncEnumerable<T>, ...)` rather than the plain `IReadOnlyCollection<T>`
  overload — deliberately, because no other test exercised the `IAsyncEnumerable<T>` overload at all, so this
  fills a real coverage gap instead of becoming a third near-duplicate of the collection-based tests. Needed
  `System.Linq.Async` (7.0.1, test-project-only `PackageReference`) for `.ToAsyncEnumerable()` since no async-LINQ
  package was referenced anywhere in the repo before.
- **`Hector.Tests.csproj` never had its own `EPPlus` reference** — it only got EPPlus transitively through
  `Hector.Excel`'s old package reference, which point 1 removed. `ExcelWriterShould.cs`/`ExcelReaderShould.cs`
  (which deliberately use raw `OfficeOpenXml` to build/verify fixtures independently of Hector's own code — a
  pre-existing, intentional testing choice, not something this migration introduced) had been silently unable to
  compile since point 1, invisible because only filtered `Hector.Excel.csproj`-only builds were run through point
  9. Point 10 re-added `EPPlus` (pinned at `7.7.3`, its pre-migration version per git history) as a **test-only**
  dependency once the real test suite could finally build again.
- **`TurnAbsoluteWebUrlsAndNothingElseIntoHyperlinks` was asserting the wrong OOXML mechanism**, also invisible
  until point 10 (same reason as above). The writer deliberately produces a `HYPERLINK()` **formula** cell (per
  the hyperlink correction above), but the test asserted EPPlus's `.Hyperlink` property, which only reads the
  unrelated *relationship*-based hyperlink mechanism (Excel's "Insert Hyperlink" feature) — confirmed via a
  throwaway check that EPPlus sees `Formula: HYPERLINK("url","url")`, correct cached `Text`, and `Hyperlink: null`
  for a cell the writer intentionally marks as a hyperlink. Fixed to assert `cell.Formula`/`cell.Text` instead.
  Not a point-10 bug — a latent test/implementation mismatch from whichever earlier point implemented hyperlink
  writing, surfaced for the first time now that the suite can build end-to-end.
- **`ExcelReader.ReadValue` silently dropped `Guid`/`TimeSpan`/`DateTimeOffset`/enum values on read**, found
  while scoping point 13's round-trip test and confirmed via an isolated probe before touching any code:
  `Convert.ChangeType` (inside `object.ConvertTo(Type)`) throws `InvalidCastException` for all four, because none
  of them are standard `IConvertible` conversion targets — `ReadValue`'s existing `catch (InvalidCastException)`
  silently swallowed that and returned the property's default (`Guid.Empty`, `TimeSpan.Zero`,
  `default(DateTimeOffset)`, the enum's zero value) instead of the actual written value. A point-10 bug, not a
  point-13 one — `ReadValue` has looked like this since the reader rewrite. Fixed in `ExcelReader.cs` by
  special-casing these four target types (via `Nullable.GetUnderlyingType` first, so `Guid?`/`TimeSpan?`/etc.
  work too) to `Guid.Parse`/`TimeSpan.Parse`/`DateTimeOffset.Parse`/`Enum.Parse` before falling through to
  `ConvertTo`; the catch clause also now catches `FormatException` (parse failures), not just
  `InvalidCastException`, to keep the same "malformed cell → property default" contract. Fixed and verified
  (`dotnet build` clean on all three TFMs) *before* point 13's round-trip test was written, so that test proves
  the fix rather than working around the bug.

### Settled decisions from earlier grilling rounds (ratified, do not re-ask)

- `HeaderMode.IgnoreHeader` — **deleted** (point 10, done); `SkipHeader` implemented alongside it (see above).
- Hidden worksheets — reader forces `ReadHiddenWorksheets = true` for parity with EPPlus (point 10, done).
- Sheet-selection errors — zero-worksheet workbook keeps `NotSupportedException("No excel sheets have been
  found")`; an out-of-range `sheetIndex`/unmatched `sheetName` throws `ArgumentOutOfRangeException` (point 10,
  done).
- `TimeSpan`/`DateTimeOffset` — written as invariant-culture text, not numeric with a time format.
- `ExcelWriterHelper`/`ExcelCell` — become **internal**, **no** `InternalsVisibleTo`; tests exercise only the
  public `ExcelWriter`/`ExcelReader` surface, same as today. (Point 12.)
- **No** throwaway POC project — the 1M-row memory test ships directly as a permanent unit test in
  `Hector.Tests/Excel`, with a **generous tolerance**, not an exact byte-count assertion (point 13).
- Push API — **fully deleted**, not kept/obsoleted (point 9, done).
- Versioning — **do not touch** `<Version>` in `Hector.Excel.csproj` (currently `3.0.0-beta3`). The user owns
  that; it was explicitly carved out of scope.
- No `nuget.config` in the repo — default feed, SpreadCheetah/Sylvan.Data.Excel resolve fine, no source-mapping
  concerns beyond the pre-existing `NU1507` warning (unrelated, ignore it).

## Remaining checklist (point 14)

Work these **in order**, one at a time, each through `grilling` first, per the process above.

**11. Reader: async overloads (temp-file copy strategy). — DONE** (commits `1fc6d32`, `822983c`, see above).
Implemented as specified: `EnsureSeekableAsync` copies a non-seekable stream to a temp file
(`FileOptions.DeleteOnClose | FileOptions.Asynchronous`, `Path.GetTempPath()`), disposed via try/finally in the
async-iterator method; Sylvan's `CreateAsync` is never called; `EnumerateRows<T>` is reused unchanged from point
10. Went one step further than the original spec: the old **sync** `Stream` overloads were deleted outright
(`822983c`) rather than kept alongside the async ones, since the async overloads now cover that case entirely.
File-path overloads remain sync-only, unchanged.

**12. Remove EPPlus-typed reader overloads; `ExcelWriterHelper`/`ExcelCell` → internal. — DONE.**
The `ExcelWorksheet`-typed `GetExcelWorksheet`/`EnumerateExcelWorksheet` overloads were already gone (couldn't
survive point 10's rewrite regardless). `ExcelWriterHelper` flipped to `internal` (no `InternalsVisibleTo`,
confirmed via grep it's only referenced inside `Hector.Excel` itself). `ExcelCell` turned out to be unused
entirely — deleted outright rather than made `internal`, since an unreferenced type has no reason to be kept.
`Hector.Tests` (net10.0) still passes all 351 tests after the change.

**13. Fill out remaining test categories from the guide's list of 10 — DONE.**
Grilled as one cross-cutting pass (not per-category, by explicit user call — a deviation from grill-list's usual
per-point gate, justified since these are mechanical test additions, not architectural decisions) then
implemented as one group. Landed in `src/Hector.Tests/Excel/`:
- **`ExcelReaderShould.cs`** gained category 7 (`StopReadingAtTheFirstBlankRowAndIgnoreAnyTrailingData`). Category
  3 was already covered pre-existing. Category 8's non-seekable-stream half was already covered by the point-11
  test (`ReadAsynchronouslyFromANonSeekableStreamViaATempFileCopy`); the `.xls`-renamed-`.xlsx` half was **dropped**
  (see below).
- **`ExcelWriterShould.cs`** gained categories 4 (`ApplyHeaderStyleAndRowStyleBandingWithTheHeaderOnRowOne`), 5
  (`ApplyTheIntegerGroupingFormatWhenFormatIntegerValuesIsEnabled`, `MergeARowStyleAndACustomNumberFormatIntoTheSameCellStyle`
  — style-merge proof is behavioral: both the custom number format and the row fill land on the same written
  cell, since `StyleId` itself is Hector/SpreadCheetah-internal and not publicly inspectable), 6
  (`KeepColumnWidthsWithinConfiguredBoundsWhenAutoFitting` — bound assertions, not pixel-exact golden constants:
  the guide's own wording is "nothing clips, nothing exceeds `MaxWidth`", and hardcoding exact pixel widths would
  just re-encode `ColumnWidthAccumulator`'s own formula in the test), and 10
  (`LeaveUrlShapedTextAsPlainTextWhenHyperlinkDetectionIsDisabled` — detection-on was already covered).
- **`ExcelIntegrationTests.cs`** (new file — categories 1, 2, 9 all exercise `ExcelWriter`/`ExcelReader` together,
  so neither single-responsibility file fit):
  - Category 2 (`PreserveEveryMappedTypeThroughAWriteThenReadCycle`) — one `AllTypesRow` POCO covering all ~17
    mapped types plus a null property, single `[Fact]`, `BeEquivalentTo`. **Writing this test surfaced a real bug**
    (see "Corrections" below) that got fixed first, as its own concern, before the test was written to prove it.
  - Category 9 (`EnumerateAnAsyncDataSourceExactlyOnceEvenUnderExactAutoFit`) — a `SingleUseAsyncEnumerable<T>`
    that throws if enumerated twice, run through `AutoFitMode.Exact` (the writer's most complex path: a temp-file
    write pass, then a re-zip pass) to prove even that path only enumerates the source once.
  - Category 1 (`KeepRetainedMemoryFlatWhenStreamingOneMillionRowsRegardlessOfAutoFitMode`) — **not**
    `GC.GetAllocatedBytesForCurrentThread()` as originally floated in grilling: that counter is cumulative bytes
    *ever* allocated (including reclaimed garbage), so for 1,000,000 rows it would report a large number even in a
    correctly-streaming implementation and prove nothing. Switched to `GC.GetTotalMemory(forceFullCollection: true)`
    before/after (retained heap, not cumulative churn), comparing `AutoFitMode.None` vs `Sample`, both asserted
    under a deliberately generous 150 MB cap — loose enough to tolerate concurrent-test noise (xunit runs test
    classes in parallel), while still orders of magnitude below what fully buffering 1,000,000 rows would need.
    Runs in ~4.4s.
- **Dropped**: the `.xls`-renamed-`.xlsx` half of category 8. Confirmed via SpreadCheetah's own README
  ("generating spreadsheet (Microsoft Excel XLSX) files") that it cannot produce a `.xls`/BIFF8 fixture, and
  nothing else in the repo (prod or test) can either — by user's own choice, not worth adding a dependency or
  hand-rolling a binary fixture for one assertion. Left as a manual/deferred check, same bucket as point 14's
  "opens cleanly in Excel/LibreOffice" check.
- All 360 tests (351 + 9 new) pass on `net10.0`; `net48` build verified clean too (the memory test needed a plain
  `using FileStream` instead of `await using` — `net48`'s `FileStream` doesn't implement `IAsyncDisposable`).

**14. Final pass.** Confirm document properties (`Author`/`Title`) are actually set in a real written file
(inspect the zip, as point 8's smoke test did). Produce a golden sample workbook + a short manual-check list for
the PR description (user opens it in Excel/LibreOffice by hand — this was explicitly deferred to a human, not
automatable). Do **not** touch the package version.

## Environment notes

- Repo root: `C:\Development\dotnet\Hector`; solution at `src\Hector.slnx`.
- Shell here is Git Bash (`Bash` tool) primarily; `PowerShell` tool also available.
- `gh` CLI is authenticated and works for fetching SpreadCheetah/Sylvan source directly from GitHub — much more
  reliable for this than guessing at raw.githubusercontent.com paths (they 404'd; use
  `gh api repos/<owner>/<repo>/contents/<path> -H "Accept: application/vnd.github.raw"` or
  `gh api "repos/<owner>/<repo>/git/trees/<branch>?recursive=1"` to list the tree first).
- Python 3 + `pip install fonttools` both work fine in this environment if another font-metrics-style task ever
  comes up.
