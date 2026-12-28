# Hector.Excel 3.0.0 — implementation guide

Date: 2026-09-14
Status: **decided, ready to implement**
Background and candidate evaluation: [`excel-streaming-library-research.md`](./excel-streaming-library-research.md)

Replace EPPlus (Polyform Noncommercial, buffers the whole workbook in memory) with
**SpreadCheetah** for writing and **Sylvan.Data.Excel** for reading. Ships as a single
package, `Hector.Excel` **3.0.0**, as a deliberate breaking change.

Scope is the `Hector.Excel` project only. Other repositories are out of scope for this
work and are not considered below.

## Settled decisions

| # | Decision | Rationale |
| --- | --- | --- |
| 1 | Writer: **SpreadCheetah 1.28.0** (MIT) | Forward-only, async, bounded memory; covers every formatting feature currently exposed |
| 2 | Reader: **Sylvan.Data.Excel 0.5.8** (MIT) | `netstandard2.0` with **zero** package dependencies; `DbDataReader` maps cleanly onto the existing mapping code; reads `.xls`/`.xlsb`, which EPPlus and MiniExcel cannot |
| 3 | **One package**, `Hector.Excel` — no reader/writer split | Caller simplicity outweighs the dependency saving |
| 4 | Version **3.0.0** (not 4.0) | 3.0.0 was never released — only `beta2`/`beta3`. One break, not two |
| 5 | **Delete the push API** (`Open`, `ExcelFile`, `ExcelSheet`) | No caller uses it; deleting it removes the multi-sheet interleaving hazard entirely rather than designing around it |
| 6 | Reader gains `sheetIndex` / `sheetName`; EPPlus-typed overloads removed | Preserves the "read a sheet other than the first" capability without leaking a library type |
| 7 | Reader gains **async overloads**, sync overloads retained | See *Reader — async strategy*; async is real I/O, not a wrapper |
| 8 | Auto-fit **stays, on by default**, reimplemented inside Hector | Must not regress; `System.Drawing` GDI+ measurement has to go regardless |
| 9 | Auto-fit gains `MinWidth` / `MaxWidth` clamps | A single long free-text cell currently produces a column hundreds of characters wide |
| 10 | Streaming write path (`IAsyncEnumerable<T>`) **ships in 3.0.0**, including `AutoFitMode.Exact` | Capability shipped ahead of demand, deliberately |
| 11 | Style callbacks become **immutable descriptors** (`ExcelStyle` record) | SpreadCheetah styles are immutable and registered once; a mutation callback cannot be expressed |
| 12 | Hyperlinks become `HYPERLINK()` formulas | The only fidelity difference in the migration; visually and functionally identical |

## Packages

Remove:

- `EPPlus` (from `Directory.Packages.props` and `Hector.Excel.csproj`)
- All `System.Drawing.Common` / GDI+ usage (`Graphics`, `Font`, `SizeF` in `ExcelWriterHelper`)

Add:

| Package | Version | `netstandard2.0` transitive deps |
| --- | --- | --- |
| `SpreadCheetah` | 1.28.0 | `Microsoft.Bcl.AsyncInterfaces` ≥ 10.0.9, `Microsoft.Bcl.Memory` ≥ 10.0.9 |
| `Sylvan.Data.Excel` | 0.5.8 | none |

Keep `FastMember` (already used by the reader) and `PolySharp`.

`System.Drawing.Color` is part of the `netstandard2.0` reference surface and stays — only
`System.Drawing.Common` (the GDI+ assembly holding `Graphics`, `Font`, `ColorTranslator`)
is removed. SpreadCheetah's own style API uses `System.Drawing.Color`, so no adapter is
needed for colours.

Target frameworks are unchanged: `netstandard2.0;net8.0;net10.0`. `LangVersion` 12 is
already set, which is the minimum for SpreadCheetah's source generator (the core library
does not require it).

## Public API

### Options

```csharp
public sealed record ExcelWriterOptions(
    string Author,
    string Title,
    bool FormatIntegerValues = false,
    bool CreateHeaderRow = true,
    bool AutoFilterHeader = true,
    ExcelStyle? HeaderStyle = null,
    Func<int, ExcelStyle?>? RowStyle = null,
    Dictionary<Type, string>? TypeFormatMap = null,
    ColumnWidthOptions? ColumnWidths = null,
    bool DetectHyperlinks = true,
    string? Subject = null);
```

The positional `Author`, `Title` prefix is preserved so existing construction sites keep
compiling; `HeaderStyleFx` / `RowStyleFx` are renamed and re-typed.

`Created` is intentionally absent. SpreadCheetah's `DocumentProperties` record is exactly
`{ Author, Subject, Title }` — it has no `Created` member — but it writes `dcterms:created`
into `docProps/core.xml` automatically at write time, which is equivalent to today's
`Properties.Created = DateTime.Now`. `Subject` is new and free.

### Styles

```csharp
public sealed record ExcelStyle(
    Color? BackgroundColor = null,   // solid fill implied when set
    Color? FontColor = null,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false);

public static class ExcelColor
{
    public static Color FromHex(string hex);   // "#4F81BD" or "4F81BD"
}
```

`ExcelColor.FromHex` exists so callers stop needing `ColorTranslator.FromHtml`, which
lives in `System.Drawing.Common` and is Windows-only from .NET 6 onwards.

Migration of a typical options factory:

```csharp
// before
HeaderStyleFx: s =>
{
    s.Fill.PatternType = ExcelFillStyle.Solid;
    s.Fill.BackgroundColor.SetColor(ColorTranslator.FromHtml("#4F81BD"));
    s.Font.Color.SetColor(Color.White);
    s.Font.Bold = true;
},
RowStyleFx: (i, s) =>
{
    if (i % 2 != 0) return;
    s.Fill.PatternType = ExcelFillStyle.Solid;
    s.Fill.BackgroundColor.SetColor(ColorTranslator.FromHtml("#DCE6F1"));
}

// after
HeaderStyle: new(BackgroundColor: ExcelColor.FromHex("#4F81BD"),
                 FontColor: Color.White,
                 Bold: true),
RowStyle: i => i % 2 == 0
    ? new ExcelStyle(BackgroundColor: ExcelColor.FromHex("#DCE6F1"))
    : null
```

**`RowStyle` receives the absolute 1-based sheet row number, with the header row as row 1**
— matching `ExcelWriterHelper.ColorRows`, which iterates from `Dimension.Start.Row`. Parity
banding written against the current API must keep working unchanged. Returning `null` means
"no row style", equivalent to today's early `return`.

### Column widths

```csharp
public enum AutoFitMode
{
    None,       // DefaultColumnWidth only
    Auto,       // default: two-pass for materialised sources, Sample otherwise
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

`ColumnWidths` always wins over a measured width, keyed by column name.

### Writer

```csharp
public sealed class ExcelWriter(ExcelWriterOptions options)
{
    public Task CreateExcelFileAsync<T>(string sheetName, IReadOnlyCollection<T> data,
        Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default);

    public Task CreateExcelFileAsync<T>(string sheetName, IAsyncEnumerable<T> data,
        Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default);

    public Task CreateExcelFileAsync(string sheetName, DataTable data,
        Stream stream, string[]? propertiesToExclude = null, CancellationToken ct = default);
}
```

Deleted: `ExcelWriter.Open`, `ExcelFile`, `ExcelSheet`, and the `T[]` overload (superseded by
`IReadOnlyCollection<T>`, which an array satisfies — existing call sites bind unchanged).

### Reader

```csharp
public static class ExcelReader
{
    public static T[] GetExcelWorksheet<T>(string filePath,
        HeaderMode headerMode = HeaderMode.HasHeader, int sheetIndex = 0, string? sheetName = null);
    public static T[] GetExcelWorksheet<T>(Stream fileStream, /* same */);

    public static IEnumerable<T> EnumerateExcelWorksheet<T>(string filePath, /* same */);
    public static IEnumerable<T> EnumerateExcelWorksheet<T>(Stream fileStream, /* same */);

    public static Task<T[]> GetExcelWorksheetAsync<T>(string filePath, /* same */,
        CancellationToken ct = default);
    public static Task<T[]> GetExcelWorksheetAsync<T>(Stream fileStream, /* same */,
        CancellationToken ct = default);

    public static IAsyncEnumerable<T> EnumerateExcelWorksheetAsync<T>(string filePath, /* same */,
        [EnumeratorCancellation] CancellationToken ct = default);
    public static IAsyncEnumerable<T> EnumerateExcelWorksheetAsync<T>(Stream fileStream, /* same */,
        [EnumeratorCancellation] CancellationToken ct = default);

    public static string[] GetSheetNames(string filePath);
    public static string[] GetSheetNames(Stream fileStream);
}
```

`sheetName` wins over `sheetIndex` when both are supplied. Deleted: both
`ExcelWorksheet`-typed overloads — `GetSheetNames` + `sheetIndex`/`sheetName` replaces the
reason they existed (opening the package yourself just to pick or sniff a sheet).

`ExcelFieldAttribute` and its semantics are unchanged.

## Writer — implementation notes

### Style registration and the combination problem

This is the one place where a direct EPPlus translation is wrong. EPPlus applies the number
format per cell (`ExcelSheet.cs:83`) and the row fill afterwards over the whole row
(`ExcelWriterHelper.ColorRows`), and the two **merge**. SpreadCheetah has no merging: a cell
carries exactly one `StyleId`, and a per-cell `StyleId` completely overrides
`RowOptions.DefaultStyle`.

So a `DateTime` cell on a banded row needs one style that is *both* `dd/MM/yyyy` and the
band fill, registered as a single `StyleId`. Cache on the pair:

```csharp
Dictionary<(ExcelStyle? RowStyle, string? NumberFormat), StyleId>
```

Record value-equality makes this work without a custom comparer. With parity banding and
three type formats that is six registered styles. The cache is also the guard: SpreadCheetah
caps the number of styles in a workbook, so a caller returning a unique `ExcelStyle` per row
must fail loudly rather than grow unbounded.

### Value mapping

`excelCell.Value = value` accepted any `object` under EPPlus. SpreadCheetah's `Cell` has
typed constructors for `string`, `int`, `long`, `float`, `double`, `decimal`, `bool`,
`DateTime` and their nullables. Everything else needs an explicit branch:

| Source | Written as |
| --- | --- |
| `short`, `byte`, `sbyte`, `uint` | widen to `int` |
| `ulong` | widen to `decimal` |
| `DBNull.Value` | empty cell — **required**: `DataRow[column]` yields this for every null |
| `enum` | `ToString()` |
| `Guid`, `TimeSpan`, `DateTimeOffset`, `char` | `ToString()` with `InvariantCulture` |
| `null` | empty cell |

`TypeFormatMap` lookup happens on the *declared* value type before widening, so an existing
`{ typeof(short), "…" }` entry keeps applying.

`FormatIntegerValues` continues to install `"###,###,###,###"` for `int` and `short`.

### Hyperlinks

`new Cell(Formula.Hyperlink(uri, text), hyperlinkStyleId)` with a style of
`FontColor = Color.Blue, Underline = true`. Detection stays on by default but is now
gated by `ExcelWriterOptions.DetectHyperlinks`, and must short-circuit on a cheap
`StartsWith("http", OrdinalIgnoreCase)` check before calling `Uri.TryCreate` — the current
code runs a full `Uri` parse on every string cell of every row.

Note for anyone reading these files back: the cell holds a formula, so a reader sees the
cached display text rather than the URL.

### Auto-fit

Three parts: a metrics table (text → pixels), an accumulator (pixels → `<cols>`), and a
deferred `StartWorksheetAsync` so rows can be measured before the sheet header is committed.
The `<cols>` element must precede `<sheetData>` in the OOXML schema, which is why a
forward-only writer has to know widths before the first row.

**Metrics table** — generated offline from Carlito's `hmtx` table (metric-compatible with
Calibri), checked in as a constant. No font file and no `System.Drawing` at runtime:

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

Non-ASCII falls back to the digit width. Headers are measured **bold** — note this differs
from today, where `Save()` runs `AutoFitColumns` *before* `ColorRows`, so the header is
measured unstyled. Headers will come out slightly wider than before. That is correct, not a
regression.

**Accumulator** — EPPlus measures `cell.Text`, the *formatted* string, so the accumulator
must apply the same number format before measuring or numeric and date columns come out too
narrow:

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

`#,##0.00`, `yyyy-MM-dd` and `###,###,###,###` are all valid .NET format strings, so
`TypeFormatMap` is reused unchanged.

**Strategy per source** — `AutoFitMode.Auto` is resolved by the *overload*, never by a
runtime type test:

| Source | Strategy | Memory | Fidelity |
| --- | --- | --- | --- |
| `IReadOnlyCollection<T>`, `DataTable` | two-pass: measure, then write | flat (already materialised) | exact |
| `IAsyncEnumerable<T>` | bounded sample buffer, `SampleRows` = 1 000 | `SampleRows × columns` cells | exact unless a wider value appears after row N |
| any, with `Mode = Exact` | temp-file + re-zip | flat | exact |

A lazy `IEnumerable<T>` must **never** be enumerated twice — a LINQ-to-DB query or a
`yield return` over a `DbDataReader` would either re-execute or throw. This is why only the
`IReadOnlyCollection<T>` and `DataTable` overloads take the two-pass path.

Sheets shorter than `SampleRows` get exact widths for free: the buffer never fills, so
measurement covers every row.

`AutoFitMode.Exact` writes the workbook to a temp file while tracking max widths, then
stream-copies the package into the destination injecting `<cols>` ahead of `<sheetData>`.
It costs one extra inflate + deflate pass (SpreadCheetah offers only `Optimal`/`Fastest`,
no store-only level). This is the most intricate piece of the migration — implement it last,
behind its own tests.

### Two passes means two property reads

The two-pass path calls every property getter twice. `Hector.Excel` already depends on
FastMember (`ExcelReader.cs:1` uses `TypeAccessor`), so use `TypeAccessor` in the writer as
well, replacing the `PropertyInfo.GetValue` path in `ExcelWriterHelper.CreateExcelCellRow`.
This is a strict improvement over today independently of auto-fit.

## Reader — implementation notes

### Async strategy

Sylvan's sync path genuinely streams: `ZipArchive` entry stream → 64 KB `StreamReader` →
`XmlReader`, pulled forward per `Read()`. Nothing grows with row count.

Sylvan's `CreateAsync` does the opposite — its own docs say *"the entire file must be
buffered in memory"*. **Do not use `CreateAsync`.** It also does not exist at all on
`netstandard2.0`, where the assembly declares zero async members.

Two further traps, both from `ZipArchive` rather than Sylvan:

- A **non-seekable** stream does not throw — `ZipArchive` silently does
  `_backingStream.CopyTo(new MemoryStream())`, landing the whole file in one contiguous LOH
  array with a 2 GB ceiling.
- `.xls` (BIFF) hard-requires seek and throws `NotSupportedException`, with no internal copy.

So the async overloads **copy the incoming stream to a temp file asynchronously, then parse
it synchronously from the resulting `FileStream`**. That gives real async I/O for the slow
part, a seekable source for the parser, bounded memory (a temp file, not the LOH), and
working `.xls` support. File-path overloads skip the copy and stream straight off disk.

Temp file: `FileOptions.DeleteOnClose | FileOptions.Asynchronous`, in `Path.GetTempPath()`
(overridable), with the handle owned by the enumerator and released in `DisposeAsync` — so
the OS reclaims it even if enumeration is abandoned or the process dies mid-read.

The one memory term that remains unbounded is Sylvan's shared-string table: materialised
lazily, never evicted, no option to cap. A file with millions of distinct strings holds them
all. No library avoids this; document it rather than fight it.

### Format detection

There is **no** `ExcelDataReader.Create(Stream)` overload — only `Create(string)` and
`Create(Stream, ExcelWorkbookType, ExcelDataReaderOptions?)`. Since the stream overloads
have no filename, sniff the magic bytes of the (now seekable) buffered file:

| Prefix | Format |
| --- | --- |
| `50 4B 03 04` | zip → `.xlsx` / `.xlsb` (distinguish by the presence of `xl/workbook.bin`) |
| `D0 CF 11 E0` | OLE2 compound file → `.xls` |

This also fixes a common real-world case: a `.xls` renamed to `.xlsx` and uploaded, which
today fails deep inside EPPlus with an unhelpful error.

An optional explicit format parameter stays available for callers that know better.

### Value conversion

Sylvan classifies cells itself — `GetExcelDataType` returns `DateTime` for date-formatted
cells, `Numeric` otherwise — so date-formatted cells arrive typed and the current
string-parse dance in `TryCastCellValue` disappears.

One behaviour must be preserved explicitly: **if the target property is `DateTime`/`DateTime?`
and `GetExcelDataType` reports `Numeric`, apply `DateTime.FromOADate`.** That is what rescues
dates stored as bare numbers with no date number-format today. Otherwise take Sylvan's typed
value and feed it through the existing `ConvertTo`.

Keep `TryCastCellValue`'s failure contract: a conversion failure yields the property type's
default rather than throwing.

### Row termination

Preserve today's contract: **stop at the first row where every mapped column is null**
(`HasNextExcelRowData`). Sylvan exposes `RowFieldCount`, which is 0 on an empty row.

Set `ExcelDataReaderOptions.IgnoreEmptyTrailingRows = true` (the default). Sylvan's own docs
warn the alternative *"can require reading a million rows only to discover that there is no
more data."*

Header reading changes shape: `GetName(i)` over `FieldCount` replaces `ReadHeader`'s
scan-until-first-null-cell.

### Error messages

The attribute-ordering path currently degrades badly: a `[ExcelField]` column name missing
from the file resolves to order `0` via `GetValueOrDefault`, which then surfaces as
`"No columns found by index N"`. Throw a direct
`"Column '<name>' declared by property '<prop>' was not found in the worksheet"` instead.

## Tests

Per `CLAUDE.md`: behaviours that matter, not coverage. All of the following are unit tests in
`src/Hector.Tests/Excel` — none need external infrastructure.

1. **Bounded memory** — write 1 000 000 rows to a `FileStream` and assert allocated bytes stay
   flat. This is the entire point of the change, so it belongs in the suite permanently, not
   in a throwaway proof of concept. Assert peak memory is unchanged between
   `AutoFitMode.None` and `AutoFitMode.Sample`.
2. **Round-trip** — write with `ExcelWriter`, read back with `ExcelReader`, values preserved,
   for every type in the value-mapping table including `DBNull` and nulls.
3. **Header modes** — all values of `HeaderMode` plus `ExcelFieldAttribute` ordering, both
   with and without attributes. Port the existing `ExcelReaderShould` cases.
4. **Styling** — header fill/font colour/bold present; `RowStyle` parity banding lands on the
   rows the caller expects, with the header as row 1.
5. **Number formats** — `TypeFormatMap` overrides, `FormatIntegerValues`, and a
   format + row-fill combination proving the styles merged into one `StyleId`.
6. **Auto-fit** — golden-file column widths on a fixture workbook; no column clips its widest
   value; no column exceeds `MaxWidth`. Widths are *not* compared against EPPlus output — the
   old `MeasureString(...) / 5.8f` was a fudge factor, not a measurement.
7. **Blank-row termination** — a sheet with data, a blank row, then trailing junk yields only
   the rows before the blank.
8. **Format sniffing** — a `.xls` renamed `.xlsx` is read correctly; a non-seekable stream is
   buffered rather than throwing.
9. **Lazy source safety** — an `IEnumerable<T>` that throws on second enumeration is never
   enumerated twice.
10. **Hyperlinks** — detection on and off; a URL-shaped string with `DetectHyperlinks = false`
    stays plain text.

Document properties (author/title) and "opens cleanly in Excel and LibreOffice" are checked
once by hand at the end; they do not need automated tests.

## Open items — proposed defaults, not yet confirmed

These were reached but not ratified. Implement as stated and flag them in the PR.

1. **`HeaderMode.IgnoreHeader` is deleted.** Today `ExcelReader.cs:141` makes `NoHeader` and
   `IgnoreHeader` behaviourally identical — both start at row 1 and map by property order —
   so `IgnoreHeader` reads the header row in as a data record. The remaining three are
   `HasHeader` (map by name, start row 2), `SkipHeader` (header exists, map by order, start
   row 2), `NoHeader` (no header, map by order, start row 1). Deleting rather than redefining
   forces a compile error instead of a silent behaviour change.
2. **`TimeSpan` / `DateTimeOffset` are written as invariant text**, not as numeric cells with
   a time format. Revisit if a real report carries one.
3. **`ExcelWriterHelper` and `ExcelCell` become `internal`.** `CreateExcelCellMatrix` was the
   main in-memory accumulator and has no place in the new design; `CreateExcelCellRow` has no
   external purpose once the push API is gone.
4. **No proof-of-concept project.** The 1M-row memory check ships as test 1 above instead.
