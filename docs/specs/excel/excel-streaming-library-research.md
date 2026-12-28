# Hector.Excel: commercial-friendly, streaming XLSX replacement

Date: 2026-09-12, revised 2026-09-14
Status: **evaluation complete, decisions ratified.** This document is the evidence and
the reasoning. The buildable specification is
[`excel-implementation-guide.md`](./excel-implementation-guide.md);
where the two disagree, the implementation guide wins.

## Recommendation

| Role | Library | Licence | netstandard2.0 | Latest |
| --- | --- | --- | --- | --- |
| **Writer** | **SpreadCheetah** | MIT | yes | 1.28.0 (2026-07-02) |
| **Reader** | **Sylvan.Data.Excel** | MIT | yes, with **zero** package dependencies | 0.5.8 (2026-08-10) |

Both were verified by downloading the `.nupkg` and enumerating the shipped
`netstandard2.0` assembly by reflection, not from documentation.

SpreadCheetah is the answer to the writing requirement. It is a purpose-built,
forward-only, **write-only** XLSX generator with async APIs that writes straight
into a caller-supplied `Stream`, and — unlike every other free candidate — it
covers *all* of the formatting features `Hector.Excel` currently exposes,
**plus** the two things LargeXlsx cannot do: document properties (author/title)
and native async. Its README benchmarks report ~15 KB of allocations for 100 000
rows on .NET 10, which is the bounded-memory guarantee you asked for.

SpreadCheetah cannot read, so a separate reader package is required. That is not
a downside: `ExcelReader` and `ExcelWriter` are already independent types with
independent concerns.

### Why not EPPlus (the current dependency)

EPPlus 7.7.3 is [Polyform Noncommercial](https://polyformproject.org/licenses/noncommercial/1.0.0/).
`ExcelFile.cs:22` and `ExcelReader.cs:16` both set
`ExcelPackage.LicenseContext = LicenseContext.NonCommercial`, which is an
explicit in-code declaration that this library is not used commercially.
Separately, EPPlus buffers the whole `ExcelPackage` in memory before `SaveAsync`.

## Current Hector.Excel contract (verified against the source)

| Area | Current behaviour (file) | SpreadCheetah equivalent |
| --- | --- | --- |
| Destination | `ExcelPackage(stream)` → `SaveAsync()` (`ExcelFile.cs`) | `Spreadsheet.CreateNewAsync(stream)` → `FinishAsync()` — incremental |
| Multiple sheets | `CreateExcelSheet` per sheet, all held open until save | `StartWorksheetAsync(name, options)`; previous sheet is flushed |
| Metadata | `Workbook.Properties.Author / Title / Created` | `SpreadCheetahOptions.DocumentProperties` is exactly `{ Author, Subject, Title }` — **there is no `Created` member** (verified by reflection on the shipped assembly). SpreadCheetah writes `dcterms:created` into `docProps/core.xml` automatically at write time, so the output is equivalent, but the API does not expose it. `Subject` is a free addition. |
| Push API | `Open()` / `CreateExcelSheet` / `WriteRow(T)` / `WriteRow(DataRow)` | direct map to `AddRowAsync(...)` — but must become async |
| Bulk API | `CreateExcelFileAsync<T>(name, T[] data, …)` materialises `ExcelCell[][]` via `ExcelWriterHelper.CreateExcelCellMatrix` | change to `IEnumerable<T>` / `IAsyncEnumerable<T>`; **delete `CreateExcelCellMatrix`** — it is the main in-memory accumulator |
| Header | row 1 written in `CreateExcelWorksheet`, styled afterwards | `AddHeaderRowAsync(names, headerStyleId)` — styled inline, no second pass |
| Auto-filter | `Cells[1,1,1,lastCol].AutoFilter` — **header row only** | `WorksheetOptions.AutoFilter = new AutoFilterOptions("A1:E1")` — set up-front. **No behavioural loss**, because the current range is already header-only and Excel expands it. |
| Values | `object?` → string/numeric/decimal/DateTime/bool/null | `Cell` ctors for `string`, `int`, `long`, `float`, `double`, `decimal`, `bool`, `DateTime` and their nullables. **Gap:** `short`, `byte`, `Guid`, `TimeSpan`, `DateTimeOffset` need an explicit widen-or-`ToString()` branch in the value mapper. |
| Number formats | `_typeFormatMap` per value type, applied per cell (`ExcelSheet.cs`) | `NumberFormat.Custom("#,##0.00")` inside a `Style`, registered once via `AddStyle` → cache `Dictionary<Type, StyleId>`. Same semantics, far fewer style records. |
| Integer format | `FormatIntegerValues` → `"###,###,###,###"` for `int`/`short` | same, one more cached `StyleId` |
| URL cells | `Uri.TryCreate` http/https → real hyperlink relationship + named style (blue, underlined) | `new Cell(Formula.Hyperlink(uri, text), hyperlinkStyleId)` with `Font { Color = Color.Blue, Underline = Underline.Single }`. Clickable and visually identical; it is a `HYPERLINK()` formula rather than a stored relationship. **Only genuine fidelity difference in the whole migration.** |
| Header style | `Action<ExcelStyle>` callback over the header range (`ExcelWriterHelper.ColorRows`) | `Style` object → `AddStyle` → pass `StyleId` to `AddHeaderRowAsync` |
| Row style | `Action<int, ExcelStyle>` callback, applied **after** all rows are written | `RowOptions.DefaultStyle` per `AddRowAsync`, or a per-cell `StyleId`. Works streaming — but the callback must be re-typed to `Func<int, ExcelStyle?>` (see *Writer API shape*). |
| Column widths | `AutoFitColumns` scans every written cell and measures text with `System.Drawing.Graphics.FromHwnd` (`ExcelWriterHelper.cs:22`) | Auto-fit is **kept**, but moves into Hector: widths are measured up-front (exactly for materialised sources, from a bounded sample for streams) and pushed into `ColumnOptions.Width` before the first row. Measurement uses an embedded font-metrics table, not `System.Drawing`. See *Column auto-fit*. |
| Import | first sheet, POCO mapping by header name / `ExcelFieldAttribute` order, 4 `HeaderMode`s, `ConvertTo`, OADate handling (`ExcelReader.cs`) | reimplement the same mapping over a forward-only reader (below) |

## Candidate comparison

| Candidate | Commercial use | Streams to file | Formatting coverage | Verdict |
| --- | --- | --- | --- | --- |
| **SpreadCheetah** 1.28.0 | MIT, unrestricted | Yes — forward-only, async, configurable `BufferSize`, ~15 KB allocated / 100k rows | Font (name/size/**colour**/bold/italic/underline/strikethrough), fill colour, borders (incl. diagonal), alignment + wrap + indent, custom & standard number formats, column/row default styles, auto-filter, freeze panes, column width, tab colour, merging, notes, data validation, conditional formatting, tables, images, **document properties** | **Choose for writing** |
| **LargeXlsx** 2.0.2 | BSD-2-Clause | Yes | Fonts/colours, fills, borders, number formats, alignment, auto-filter | Viable, but no document properties (author/title are in the current contract), no async API, and a smaller feature/maintenance surface. Runner-up. |
| **MiniExcel** 1.46.0 | Apache-2.0 | Yes (deferred `IEnumerable`, `IDataReader`) | **Insufficient as the writer.** Stable docs cover table style, filter, formats and widths but not the per-cell font/fill/border API the current callbacks require; v2 styling is preview-only. | **Reject** — see *Reader choice*; it cannot read `.xls` or `.xlsb` |
| **Sylvan.Data.Excel** 0.5.8 | MIT | Read-only, streaming `DbDataReader`; xlsx/xlsb/xls | n/a | **Choose for reading** |
| **ExcelDataReader** 3.9.0 | MIT | Read-only, streaming | n/a | Acceptable reader fallback |
| **ClosedXML** 0.105.1 | MIT | No — [maintainers confirm everything is in memory](https://github.com/ClosedXML/ClosedXML/issues/1241) | Rich | Reject: fails the memory requirement |
| **NPOI** 2.8.0 | Apache-2.0 text **plus an [OSMF EULA](https://github.com/nissl-lab/npoi/blob/master/OSMFEULA.txt) since 2.8.0 requiring a monthly maintenance fee from any organisation generating revenue ≥ $10k/yr** | SXSSF spills to temp files | Good | **Reject** — same class of problem as EPPlus |
| **Open XML SDK** | MIT | `OpenXmlWriter` is forward-only for XML parts, but the SDK cautions that .NET ZIP package handling is not end-to-end streaming | Complete (raw OOXML) | Escape hatch only; high build/maintain cost |
| **FastExcel** | MIT | Not a row-at-a-time writer | Its README says it is not meant to replace formatted-Excel packages | Reject |

## Reader choice — Sylvan.Data.Excel

`ExcelReader` needs only: open a worksheet from a path or `Stream`, read the header
row, then read rows left-to-right with per-cell values. Neither candidate needs the
random `Cells[row, col]` access the current implementation uses.

The tiebreaker originally proposed for MiniExcel — one vendor for both halves — was
void once SpreadCheetah was chosen as the writer. What settled it was capability, not
preference:

- **MiniExcel cannot read `.xls` or `.xlsb` at all.** Its `ExcelType` enum is
  `{ XLSX, CSV, UNKNOWN }`; a binary string scan of the shipped `netstandard2.0`
  assembly finds no `xlsb`, no `BIFF`, no `CompoundDocument`. `Hector.Excel` is handed
  `.xls` files today, and EPPlus silently fails on them — so this is a live defect the
  replacement should fix, not a hypothetical.
- **Sylvan reads `.xlsx`, `.xlsb` and `.xls`**, and exposes `GetExcelDataType`,
  `GetDateTime` and `GetFormat`/`FormatKind` — precisely the number-format inspection
  that `TryCastCellValue` currently reimplements by stringifying the cell and parsing
  it as an OADate.
- **Sylvan's `netstandard2.0` package has no dependencies at all.** MiniExcel pulls
  `Microsoft.Bcl.AsyncInterfaces`.
- MiniExcel's row shape (`IDictionary<string, object>`) allocates a dictionary per row,
  and in header-less mode keys rows by spreadsheet column letter (`"A"`, `"B"`), which
  fits the existing order-based mapping worse than a `DbDataReader` ordinal.

Version optics favour MiniExcel (1.46.0 vs 0.5.8) but nothing else does, and the
single-maintainer risk is already accepted for SpreadCheetah.

One compliance note: Sylvan publishes its MIT licence as a `license.txt` **file** with
an empty `licenseExpression` field on nuget.org, so SPDX-expression scanners report it
as *unknown*. It is MIT; the metadata is just old-style.

### Memory behaviour of the Sylvan read path (verified from source)

| Path | Behaviour |
| --- | --- |
| Sync, file path or `FileStream` | **True streaming.** `ZipArchive` entry stream → 64 KB `StreamReader` → `XmlReader`, pulled per `Read()`. Per-row state is cleared in place; nothing grows with row count. |
| Sync, **non-seekable** stream | Does **not** throw — `ZipArchive` silently copies the whole file into a contiguous `MemoryStream` (LOH, 2 GB ceiling). |
| `CreateAsync` | Always buffers the entire file. Its own docs: *"In this mode, the entire file must be buffered in memory."* Also **absent entirely on `netstandard2.0`**, where the assembly declares zero async members. |
| `.xls` | Hard-requires a seekable stream (throws `NotSupportedException`, no internal copy) and loads its full shared-string table eagerly. |

The one unbounded term on every path is the shared-string table: materialised lazily,
never evicted, with no option to cap it. No library avoids this — it is how XLSX stores
strings.

The consequence for the API is in the implementation guide: async overloads copy to a
temp **file** and then parse synchronously, which buys real async I/O, a seekable
source, bounded memory, and working `.xls` support in one move. `CreateAsync` is never
called.

## Column auto-fit — implemented inside Hector.Excel

**Decision: auto-fit stays, on by default.** It cannot come from the writer
library, so `Hector.Excel` owns it.

The constraint is structural, not a SpreadCheetah weakness: in the OOXML
`CT_Worksheet` sequence the `<cols>` element must appear *before* `<sheetData>`,
so a forward-only writer has to be told the widths before the first row. That is
why SpreadCheetah closed *Autosize column width/row height*
([#133](https://github.com/sveinungf/spreadcheetah/issues/133)) as **not
planned**, and why MiniExcel's auto-width requires `FastMode` — which switches
its zip to a **seekable** stream so it can go back and patch the reserved
`<cols>` block ([#682](https://github.com/mini-software/MiniExcel/issues/682),
[#695](https://github.com/mini-software/MiniExcel/pull/695)).

The problem splits into two independent halves.

### 1. Measuring text width without `System.Drawing`

`Graphics.FromHwnd(IntPtr.Zero)` is Windows-only and `System.Drawing.Common` 6.0+
throws `PlatformNotSupportedException` elsewhere, so this half has to be
rewritten no matter what. (The current divisor `/ 5.8f` is a fudge factor, so
today's output is already an approximation, not a true measurement.)

| Option | Deps | Accuracy | Licence | Verdict |
| --- | --- | --- | --- | --- |
| **Embedded advance-width table** for the default font, generated offline from Carlito's `hmtx` (Carlito is metric-compatible with Calibri) | none | Exact for Calibri/Carlito; fallback average for non-Latin | table is our own data; Carlito is SIL OFL and is not redistributed, only its metrics | **Chosen** |
| `SixLabors.Fonts` (what ClosedXML's `DefaultGraphicEngine` uses) | 1 managed pkg | Exact, any font | **Trap:** v2.0+ is the Six Labors Split License — Apache-2.0 only for open source, non-profits, or revenue < $1M, *or* when consumed transitively. A **direct** dependency in closed-source commercial code needs a paid licence. v1.0.1 is plain Apache-2.0 but unmaintained. | Reject — same class of problem as EPPlus |
| `SkiaSharp` | native binaries per RID | Exact | MIT | Reject — too heavy for a netstandard2.0 BCL library |
| `text.Length` character count | none | Wrong for proportional fonts (`W` vs `i`) | — | Fallback only |

Pixels convert to Excel width units with the documented formula
`width = Truncate((pixels + 5) / MDW * 256) / 256`, where MDW is the maximum
digit width — 7 px for Calibri 11 at 96 dpi and the 5 px is Excel's fixed
padding ([MS-OI29500 §18.3.1.13](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/727f4736-6cba-40e3-b4d3-ce319885780e)).

Two things EPPlus gets for free that the replacement must do explicitly:

- EPPlus measures `cell.Text`, the **formatted** string. The measurer must apply
  the same number format (`#,##0.00`, `yyyy-MM-dd`, `###,###,###,###`) before
  measuring, or those columns come out too narrow.
- Header cells are bold. Use a bold metrics table or a bold factor (≈1.06 for
  Calibri).

### 2. Knowing the widths before the first row

| Strategy | Memory | Fidelity vs EPPlus | Applies to |
| --- | --- | --- | --- |
| **Two-pass over a materialised source** — measure the collection, then write it | flat (source already in memory) | **Exact** | `T[]`, `IList<T>`, `DataTable` — i.e. *every current caller*, since the bulk API takes `T[]` today |
| **Bounded sample buffer** — hold the first N rows, measure header + those rows, emit `<cols>`, flush the buffer, then stream the rest | N rows (N configurable, default 1 000) | Exact unless a wider value appears after row N | lazy `IEnumerable<T>`, `IAsyncEnumerable<T>`, and the push API (`WriteRowAsync`) |
| **Temp-file + re-zip** — write the workbook to a temp file tracking max widths, then stream-copy the package into the destination injecting `<cols>` ahead of `<sheetData>` | flat | Exact | opt-in escape hatch for unbounded streams that must be exact; costs one extra inflate+deflate pass (SpreadCheetah has no `NoCompression` level — only `Optimal`/`Fastest`) |
| **Explicit widths** from options | flat | caller's call | any |
| `WorksheetOptions.DefaultColumnWidth` | flat | none | blanket fallback |

Note the first row: `CreateExcelFileAsync<T>(name, T[] data, …)` is already fed a
materialised array, so **the default path gives byte-for-byte-equivalent
auto-fit for existing callers** while still removing the `System.Drawing`
dependency. Streaming callers are the only ones who trade exactness for
bounded memory, and that is the trade they opted into.

### 3. Proposed shape

```csharp
public enum AutoFitMode
{
    None,       // DefaultColumnWidth only
    Auto,       // default: two-pass if the source is a collection, otherwise Sample
    Sample,     // always the bounded buffer
    Exact,      // force temp-file + re-zip, even for one-shot streams
    Explicit    // widths come from ColumnWidths only
}

public sealed record ColumnWidthOptions(
    AutoFitMode Mode = AutoFitMode.Auto,
    double MinWidth = 8,
    double MaxWidth = 60,
    double Padding = 0.75,
    int SampleRows = 1_000,
    IReadOnlyDictionary<string, double>? ColumnWidths = null);
```

`MaxWidth` is **new** behaviour and a deliberate improvement: today a single long
free-text cell produces a column hundreds of characters wide, because
`AutoFitColumns` has no clamp. `ColumnWidths` always wins over a measured width,
per column name.

**Resolved:** `SampleRows` defaults to 1 000, and `Exact` ships in 3.0.0 rather
than being deferred. Note that sheets shorter than `SampleRows` get exact widths
for free — the buffer never fills, so measurement covers every row.

Also resolved: `AutoFitMode.Auto` is decided by the **overload**, never by a
runtime type test. Only `IReadOnlyCollection<T>` and `DataTable` take the
two-pass path; a lazy `IEnumerable<T>` must never be enumerated twice, since a
LINQ-to-DB query or a `yield return` over a `DbDataReader` would silently
re-execute or throw.

### 4. Implementation sketch

Three moving parts: a metrics table (text to pixels), an accumulator (pixels to
`<cols>`), and a deferred `StartWorksheetAsync` so rows can be inspected before
the sheet header is committed.

**Metrics table.** One build-time step, run once by a developer, output checked
in as a constant - at runtime there is no font file and no `System.Drawing`:

```csharp
// tool: read Carlito.ttf, head.unitsPerEm (2048), hmtx advance per glyph
// px(char) at 11pt/96dpi = advance / unitsPerEm * 11 * (96/72)
static readonly float[] CalibriRegular11 = [ /* 95 floats, chars 0x20..0x7E */ ];

internal static float MeasurePx(ReadOnlySpan<char> text, bool bold, float fontSize)
{
    float px = 0;
    foreach (char c in text)
        px += (uint)(c - 32) < 95 ? CalibriRegular11[c - 32] : CalibriRegular11['0' - 32];
    px *= fontSize / 11f;
    return bold ? px * 1.06f : px;
}
```

Non-ASCII falls back to the digit width; CJK would need a second table.

**Accumulator.** EPPlus measures `cell.Text`, so the accumulator formats the
value with the same number format the cell will carry, then measures that:

```csharp
sealed class ColumnWidthAccumulator(int columnCount, ColumnWidthOptions o)
{
    readonly float[] _maxPx = new float[columnCount];

    public void Observe(int col, object? value, string? numberFormat, bool bold)
    {
        string text = value switch
        {
            null => "",
            IFormattable f when numberFormat is not null => f.ToString(numberFormat, CultureInfo.CurrentCulture),
            _ => value.ToString() ?? ""
        };
        _maxPx[col] = Math.Max(_maxPx[col], FontMetrics.MeasurePx(text, bold, 11f));
    }

    public WorksheetOptions Build()
    {
        WorksheetOptions ws = new();
        for (int i = 0; i < _maxPx.Length; i++)
        {
            // MDW = 7px for Calibri 11 @96dpi; +5px is Excel's fixed cell padding
            double w = Math.Truncate((_maxPx[i] + 5) / 7.0 * 256) / 256 + o.Padding;
            ws.Column(i + 1).Width = Math.Clamp(w, o.MinWidth, o.MaxWidth);
        }
        return ws;
    }
}
```

`#,##0.00`, `yyyy-MM-dd` and `###,###,###,###` are all valid .NET format strings,
so the existing `TypeFormatMap` is reused unchanged.

**Feeding it - materialised source (exact, no buffering):**

```csharp
foreach (T item in data)                                 // pass 1: measure only
    for (int c = 0; c < props.Length; c++)
        acc.Observe(c, props[c].GetValue(item), FormatFor(props[c]), bold: false);
foreach (string h in headers) acc.Observe(..., bold: true);

await spreadsheet.StartWorksheetAsync(name, acc.Build());     // widths known
foreach (T item in data) await spreadsheet.AddRowAsync(...);  // pass 2: write
```

**Feeding it - streaming source (bounded buffer):**

```csharp
List<Cell[]> pending = new(o.SampleRows);
await foreach (T item in source)
{
    Cell[] row = MapRow(item);
    if (!_started)
    {
        Observe(row);
        pending.Add(row);
        if (pending.Count < o.SampleRows) continue;   // still sampling
        await StartAsync(acc.Build());                // commit <cols>
        foreach (Cell[] r in pending) await spreadsheet.AddRowAsync(r);
        pending.Clear();
        continue;
    }
    await spreadsheet.AddRowAsync(row);
}
await FlushIfNeverStartedAsync();   // sheets shorter than SampleRows: exact, for free
```

Peak extra memory is `SampleRows x columns` cells and flat forever after - the
only accumulation left in the writer, bounded by a knob rather than by row count.

**Files touched:**

| File | Change |
| --- | --- |
| `ExcelWriterHelper.AutoFitColumns` | deleted, together with `System.Drawing` |
| new `FontMetrics.cs` | generated width table + `MeasurePx` |
| new `ColumnWidthAccumulator.cs` | `Observe` / `Build` |
| `ExcelSheetOptions` | gains `ColumnWidthOptions` |
| writer internals | hold the accumulator and the pending buffer; defer `StartWorksheetAsync` to the first flush |

## Writer API shape — superseded

**The elaborate no-handle design below was discarded.** It defends against
interleaved writes across two open worksheets — a hazard that only exists because
the push API (`Open` / `CreateExcelSheet` / `WriteRow`) hands out live sheet
objects. Since no caller uses the push API and no caller writes more than one
sheet, the decision was to **delete the push API outright** rather than redesign
it. The problem then stops existing, and with it the `ExcelWorkbookWriter`
reshape, the `CompleteAsync` contract, and the `ExcelRow` heterogeneous overload.

The surviving writer surface is three `ExcelWriter.CreateExcelFileAsync` overloads
— see the implementation guide. The analysis is kept below because the underlying
SpreadCheetah constraint it describes is real and shapes the auto-fit design.

---

SpreadCheetah has no per-worksheet object: `AddRowAsync` hangs off `Spreadsheet`
and writes to whichever worksheet is currently active, and `StartWorksheetAsync`
finishes the previous sheet - deflating and committing its zip entry. Appending
a row to an earlier sheet would mean reopening an already-compressed entry. That
is the same forward-only property that buys the flat memory profile.

Today's API cannot express that constraint. `ExcelFile` hands out a live
`ExcelSheet` per worksheet and retains them all (`ExcelFile.cs:15`), each with
its own row cursor (`ExcelSheet.cs:26`) writing through random-access
`Cells[row, col]`. Nothing reaches the stream until `SaveAsync()` at the very
end, so this is legal today and would silently corrupt output afterwards:

```csharp
using ExcelFile file = writer.Open(stream);
ExcelSheet orders = file.CreateExcelSheet<Order>("Orders");
ExcelSheet lines  = file.CreateExcelSheet<Line>("Lines");

foreach (Order o in source)
{
    orders.WriteRow(o);                              // interleaved...
    foreach (Line l in o.Lines) lines.WriteRow(l);   // ...across two sheets
}
```

Nothing in this repository does that - `ExcelWriter` creates exactly one sheet -
but the public `Open()` / `CreateExcelSheet` pair makes it reachable, so the
consumer repositories must be grepped for `CreateExcelSheet` before 4.0 lands.

### The shape: no type represents an open sheet

A runtime guard is not enough; the mistake should have no syntax. A `ref struct`
handle would be compiler-enforced non-escaping, but it cannot live across an
`await` nor be a `Func<>` type argument, so it is incompatible with an async
writer. A scoped `Func<ExcelSheetWriter<T>, Task>` callback still hands out a
capturable handle. The only shape that actually prevents interleaving is to have
no handle at all: the caller passes the *data*, and `WriteSheetAsync` returns
when that sheet is closed.

```csharp
public sealed record ExcelWorkbookOptions(
    string? Author = null, string? Title = null,
    DateTime? Created = null, int BufferSize = 65536);

public sealed record ExcelSheetOptions(
    bool CreateHeaderRow = true,
    bool AutoFilterHeader = true,
    bool FormatIntegerValues = false,
    IReadOnlyDictionary<Type, string>? TypeFormatMap = null,
    ExcelStyle? HeaderStyle = null,              // Hector-owned, not EPPlus
    Func<int, ExcelStyle?>? RowStyle = null,
    ColumnWidthOptions? ColumnWidths = null);

public sealed class ExcelWorkbookWriter : IAsyncDisposable
{
    public static Task<ExcelWorkbookWriter> CreateAsync(
        Stream stream, ExcelWorkbookOptions? options = null, CancellationToken ct = default);

    // materialised source -> exact auto-fit, zero buffering
    public Task WriteSheetAsync<T>(string name, IReadOnlyCollection<T> rows,
        ExcelSheetOptions? options = null, string[]? exclude = null, CancellationToken ct = default);

    // one-shot stream -> sampled auto-fit, flat memory
    public Task WriteSheetAsync<T>(string name, IAsyncEnumerable<T> rows, ...);

    public Task WriteSheetAsync(string name, DataTable table, ...);

    // heterogeneous rows in one sheet (e.g. a totals row not shaped like T)
    public Task WriteSheetAsync(string name, IReadOnlyList<string> columns,
        IAsyncEnumerable<ExcelRow> rows, ...);

    public Task CompleteAsync(CancellationToken ct = default);
}
```

Splitting the options is part of the reshape: `Author` / `Title` are
workbook-wide, but header style, number formats and column widths are per-sheet
concerns that today are crammed into one `ExcelWriterOptions` and applied
globally.

```csharp
await using ExcelWorkbookWriter wb = await ExcelWorkbookWriter.CreateAsync(stream, new("Hector", "Orders"));

await wb.WriteSheetAsync("Orders", orders);                // exact widths
await wb.WriteSheetAsync("Lines", QueryLinesAsync(ct));    // sampled widths
await wb.CompleteAsync();
```

### What it fixes

| Problem in today's API | Fixed by |
| --- | --- |
| Two live `ExcelSheet` objects, interleaved writes | no type represents an open sheet |
| `ExcelSheet.Save()` - must be remembered, and means "auto-fit + colour", not "save" | the sheet finishes when the call returns |
| `ExcelFile.SaveAsync()` vs `ExcelSheet.Save()` confusion | one terminal `CompleteAsync` |
| `_excelRow` cursor per sheet | no cursors; `RowStyle` receives the index from the writer |
| Deferred `StartWorksheetAsync` needed for auto-fit | invisible - the library owns when a sheet actually starts |
| EPPlus types (`ExcelStyle`, `ExcelWorksheet`) in the public surface | Hector-owned `ExcelStyle` descriptor |

`ExcelWriter.CreateExcelFileAsync<T>(name, T[], stream)` survives as a thin
single-sheet facade over `CreateAsync` + one `WriteSheetAsync` + `CompleteAsync`,
so the most common caller barely changes.

### Migrating push callers

Push becomes a C# iterator - the loop body is unchanged, it `yield return`s
instead of calling `WriteRow`:

```csharp
// today
using ExcelFile file = writer.Open(stream);
ExcelSheet sheet = file.CreateExcelSheet<Order>("Orders");
while (reader.Read()) sheet.WriteRow(Map(reader));
sheet.Save();
await file.SaveAsync();

// after
await using ExcelWorkbookWriter wb = await ExcelWorkbookWriter.CreateAsync(stream, new("Hector", "Orders"));
await wb.WriteSheetAsync("Orders", ReadOrdersAsync(reader, ct));
await wb.CompleteAsync();

static async IAsyncEnumerable<Order> ReadOrdersAsync(DbDataReader r, [EnumeratorCancellation] CancellationToken ct)
{
    while (await r.ReadAsync(ct)) yield return Map(r);
}
```

Enumerables are lazy, so nothing is materialised and the sheet list can still be
built dynamically; only interleaving is lost.

Two consequences worth stating plainly:

- `CompleteAsync` is mandatory; `DisposeAsync` without it does **not** finish the
  file. Deliberate: a failed export should leave no readable workbook rather than
  a silently truncated one.
- The genuinely interleaved producer - walk a source once, emit to two sheets -
  remains impossible, and no API shape changes that; it is the XLSX format. The
  caller enumerates twice or buffers. This is the only migration that is not
  mechanical.

## Decisions

1. **Writer: SpreadCheetah. Reader: Sylvan.Data.Excel.** One package,
   `Hector.Excel`, not split.
2. **Hyperlinks become `HYPERLINK()` formulas.** Today `ExcelSheet.WriteRow`
   detects http/https strings and writes a real hyperlink *relationship* plus a
   named blue/underlined style. SpreadCheetah expresses links as
   `new Cell(Formula.Hyperlink(uri, text), styleId)`. The result is clickable
   and styled blue + underlined identically, but it is a formula, not a stored
   relationship — the only fidelity difference in the whole migration. Accepted,
   and now switchable via `DetectHyperlinks`.
3. **The public API breaks — ships as Hector.Excel 3.0.0**, not 4.0: 3.0.0 was
   never released, only `beta2`/`beta3`, so this is one break rather than two.
   - The push API — `ExcelWriter.Open`, `ExcelFile`, `ExcelSheet` — is
     **deleted**, not replaced. Nothing uses it, and deleting it removes the
     multi-sheet interleaving hazard rather than designing around it.
   - `ExcelWriterOptions` keeps its positional `Author`, `Title` prefix so
     construction sites keep compiling, but the EPPlus-typed callbacks
     (`Action<ExcelStyle>` / `Action<int, ExcelStyle>`, `DTOs.cs:9`) become a
     Hector-owned immutable `ExcelStyle` record plus `Func<int, ExcelStyle?>`.
     SpreadCheetah styles are immutable and registered once, so a mutation
     callback cannot be expressed.
   - `ExcelReader.GetExcelWorksheet<T>(ExcelWorksheet, …)` and
     `EnumerateExcelWorksheet<T>(ExcelWorksheet, …)` take EPPlus's
     `ExcelWorksheet` and are removed — but the *capability* they were used for
     (pick a sheet other than the first, inspect before committing) is preserved
     by `sheetIndex` / `sheetName` parameters and a `GetSheetNames` helper.
   - `ExcelWriterHelper.CreateExcelCellMatrix` is deleted — it is the main
     in-memory accumulator — and `CreateExcelFileAsync` takes
     `IReadOnlyCollection<T>` / `IAsyncEnumerable<T>` / `DataTable`.
   - Auto-fit survives but is re-specified: `ColumnWidthOptions` with
     `MinWidth` / `MaxWidth` clamps. The clamp is a deliberate behaviour change
     — today one long free-text cell yields a column hundreds of characters wide.
4. **The streaming write path ships in 3.0.0**, including `AutoFitMode.Exact`,
   even though no caller streams yet.
5. **The reader gains async overloads.** They copy to a temp file asynchronously
   and then parse synchronously; Sylvan's own `CreateAsync` is never called
   because it buffers the whole file and does not exist on `netstandard2.0`.

### Corrections made during review

- The claim that `SpreadCheetahOptions.DocumentProperties` exposes `Created` was
  **wrong**. It is `{ Author, Subject, Title }`. Output is still equivalent
  because `dcterms:created` is written automatically.
- MiniExcel was listed as a viable reader. It **cannot read `.xls` or `.xlsb`**,
  which rules it out.
- Sylvan's async API was assumed available. It does not exist on
  `netstandard2.0` and buffers the entire file where it does exist.

## Acceptance criteria

The throwaway proof of concept was dropped — everything worth proving is worth
keeping, so it ships as tests in `Hector.Tests/Excel` instead. The full list
is in the implementation guide; the load-bearing ones:

1. Flat memory writing 1 000 000 rows to a `FileStream`: no `ExcelCell[][]`,
   `List<ExcelCell[]>` or `DataTable` accumulation, only the write buffer, a
   fixed `StyleId` cache and (in `Sample` mode) the bounded row buffer. Peak
   memory unchanged between `AutoFitMode.None` and `AutoFitMode.Sample`.
2. The workbook opens cleanly in Excel and LibreOffice with header row,
   auto-filter, decimal/date/integer formats, a coloured bold header, per-row
   styling, and blue underlined clickable links. Checked by hand once.
3. Author and title present in the document properties.
4. Column widths on a fixture workbook: nothing clipped, nothing above
   `MaxWidth`, committed as a golden file. **Not** compared against EPPlus —
   `MeasureString(...) / 5.8f` was a fudge factor, not a measurement, so "within
   ±1 character of today" was never an achievable target.
5. The rewritten reader passes the existing `Hector.Tests/Excel` suite for
   every `HeaderMode` value and `ExcelFieldAttribute` ordering.
6. Export succeeds on Linux — no `System.Drawing.Common` dependency remains.

## Sources

- [SpreadCheetah — README, features, benchmarks, MIT licence](https://github.com/sveinungf/spreadcheetah)
- [SpreadCheetah wiki — supported functionality](https://github.com/sveinungf/spreadcheetah/wiki), [styling](https://github.com/sveinungf/spreadcheetah/wiki/Styling), [source generator](https://github.com/sveinungf/spreadcheetah/wiki/Source-generator)
- SpreadCheetah public API surface verified from `SpreadCheetah.Test/Tests/PublicApiTests.PublicApi_Generate.DotNet8_0.verified.txt` on `main`
- [LargeXlsx — README and licence](https://github.com/salvois/LargeXlsx)
- [MiniExcel — Apache-2.0 licence](https://github.com/mini-software/MiniExcel/blob/master/LICENSE)
- [Sylvan.Data.Excel](https://github.com/MarkPflug/Sylvan.Data.Excel) (MIT, verified from the 0.5.8 package's `license.txt`)
- [NPOI OSMF maintenance-fee EULA](https://github.com/nissl-lab/npoi/blob/master/OSMFEULA.txt), [Open Source Maintenance Fee](https://opensourcemaintenancefee.org/consumers/)
- [ClosedXML in-memory confirmation](https://github.com/ClosedXML/ClosedXML/issues/1241)
- [Open XML SDK](https://github.com/dotnet/Open-XML-SDK)
- [SpreadCheetah #133 — autosize column width, closed *not planned*](https://github.com/sveinungf/spreadcheetah/issues/133)
- [MiniExcel #682 — auto column width requires `FastMode` (seekable zip)](https://github.com/mini-software/MiniExcel/issues/682)
- [MS-OI29500 §18.3.1.13 — `col`, column width formula and max digit width](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/727f4736-6cba-40e3-b4d3-ce319885780e)
- [ClosedXML graphic engine — SixLabors.Fonts + embedded Carlito metrics](https://docs.closedxml.io/en/latest/features/graphic-engine.html)
- [Six Labors split-licence terms (Apache-2.0 vs commercial, $1M threshold, transitive carve-out)](https://sixlabors.com/posts/license-changes/)
- Version/publish dates from the NuGet registration API, checked 2026-09-12.
