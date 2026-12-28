# Hector.Excel — per-cell styling (`CellStyle`)

**Status:** planned. Not committed; the package version is bumped by the maintainer.

## Goal

`ExcelWriterOptions` styles by row only (`HeaderStyle`, `RowStyle(int row)`). Reports that need a different color per
column (colored headers) or per cell depending on the row's values (e.g. "consumed > estimated" in red) cannot be
written. Add a per-cell hook and keep `RowStyle` as is.

## API

New trailing optional member of `ExcelWriterOptions`:

```csharp
Func<int, int, object?[], ExcelStyle?>? CellStyle = null
// (rowNumber, columnIndex, rowValues) -> style, null = nothing added
```

- `rowNumber`: same numbering as `RowStyle` (1-based; the header is row 1 when `CreateHeaderRow` is on).
- `columnIndex`: 0-based, index into `rowValues`.
- `rowValues`: the row's values, one per column. For the header row it holds the column names. The array is reused
  by the row sources between rows: the callback must not keep a reference to it.
- Called for the header row too, so headers can be colored per column.
- Must be a pure function of its arguments: with `AutoFitMode.Sample`/`Exact` on materialised sources the writer reads
  the rows twice (measure pass, write pass) and calls it in both.
- Colors stay `System.Drawing.Color`; `ExcelColor.FromHex` already exists. Nothing hex-specific is added to the writer.
- No per-column number format (out of scope). The 256 distinct styles cap is unchanged.

## Precedence

`HeaderStyle` → `RowStyle(row)` → `CellStyle(row, col, values)`, merged by the existing `MergeHeaderAndRowStyle`
(second argument wins): colors and alignment of the later one replace the earlier; `Bold`/`Italic`/`Underline`/`WrapText`
are OR-ed, so `CellStyle` cannot switch off a flag set by an earlier layer.

## Implementation (`Hector.Excel`)

All entry points (typed, `DataTable`, untyped, multi-sheet) go through `BuildRow` / `WriteHeaderIfNeededAsync` /
`CreateAccumulator` / `BuildWorksheetOptionsAsync`, so the change is local to `ExcelWriter.cs` and `DTOs.cs`:

1. `DTOs.cs`: add `CellStyle` with an XML doc (numbering, purity, no kept reference, merge order).
2. `ExcelWriter.ResolveCellStyle(rowStyle, rowNumber, column, values)`: returns `rowStyle` when `CellStyle` is null,
   otherwise `MergeHeaderAndRowStyle(rowStyle, CellStyle(...))`.
3. `BuildRow`: style per cell (also for the hyperlink branch); the width accumulator receives the cell's `Bold`.
4. `WriteHeaderIfNeededAsync`: with `CellStyle` set the header is written as styled string cells (one style per column);
   without it the current `AddHeaderRowAsync` path is untouched.
5. Width measurement: header weight per column (`CreateAccumulator`) and per-cell weight in the Sample pre-pass of
   `BuildWorksheetOptionsAsync` (today both use a single row-level `Bold`).

## Tests (`Hector.Tests/Excel`)

No new class: the helpers (`Reopen`, `Argb`, `_options`) are private to the existing classes and the `RowStyle` tests
live next to the ones added here.

`ExcelWriterShould.cs`:
1. `ColorEachHeaderCellByItsColumnWhenCellStyleIsSet` — header colors differ per column; callback gets the column names on row 1.
2. `ColorACellFromTheValuesOfItsRow` — a cell is colored only on rows whose values satisfy a condition.
3. `LetCellStyleOverrideRowStyleAndHeaderStyle` — colors replaced, `Bold` OR-ed.
4. `KeepTheRowStyleWhenCellStyleReturnsNull`.
5. `LeaveCellsUnstyledInsteadOfFailingWhenCellStyleExceedsTheStyleLimit` — mirror of the `RowStyle` cap test.

`ExcelColumnWidthModesShould.cs`:
6. `MeasureBoldCellsWiderThanRegularOnes` — extend `MeasureFirstColumnWidthAsync` with an optional `cellStyle`.

Run `dotnet test src/Hector.Tests`.

## Wiki (same change, `docs/wiki/Base-Libraries/Excel/`)

- `ExcelWriterOptions.md`: new `CellStyle` row/section.
- `ExcelStyle.md`: precedence of the three layers.
- New `Cell-Styling.md`: headers colored per column, rule driven by row values, purity and the 256 cap; linked from `Excel.md`.
- No Migration Guide entry (additive).

## Delivery

1. Branch `feature/excel-cell-style` in `ReturnManagement-Common`, uncommitted.
2. Local `.nupkg` (feed outside any repo) to try Jek.Backend. The version is chosen by the maintainer.
3. Jek.Backend work: see `docs/excel-report-colors-plan.md` in `RemiraItalia-Jek`.
