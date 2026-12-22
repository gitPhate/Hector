# 09. Hector.Excel

Code: `src/Hector.Excel` (`ExcelWriter`, `ExcelReader`, the `ExcelSheet` types, options and attributes).
Tests: `src/Hector.Excel.Tests` (10 `*Should` classes and `ExcelIntegrationTests`, 483 tests, green, about 31 s).

## Verdict

The suite is broad and mostly tests behaviour: it reopens the written file with ClosedXML and round-trips
through the reader. The column mapping rules (`ExcelReaderColumnMappingShould`) are the best covered part.

The gaps: several public APIs have no test at all (the reader's file path overloads, `ExcelColor.FromHex`,
the success path of `GetSheetNames`), the "integration" class needs no infrastructure, some tests on
internal classes assert internal numbers instead of the result, and one test depends on the machine
culture. The review found **six bugs**, all confirmed by running a probe against the current code. One of
them is hidden by a test that checks the format of a cell but not its value.

## Bugs to fix

Each one is fixed together with the tests that expose it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `ExcelValueMapper.ToCell` ([#62](https://github.com/gitPhate/Hector/issues/62)) | `ushort` has no `case` and falls into the default branch: the value is written as **text**. With `FormatIntegerValues` the `#,##0` format lands on a text cell. | A numeric cell, as for the other integer types. |
| 2 | `ExcelSheetName.ValidateAll` ([#63](https://github.com/gitPhate/Hector/issues/63)) | A duplicate sheet name throws `ArgumentException` with `ParamName = "sheetNames"`, an internal parameter the caller never saw. | `ParamName = "sheets"`. |
| 3 | `ExcelWriter.CreateExcelFileAsync`, null arguments ([#64](https://github.com/gitPhate/Hector/issues/64)) | Null `data` throws `NullReferenceException` **after part of the file has been written** to the stream. Null `sheets` throws `NullReferenceException`. | `ArgumentNullException` with the parameter name, before anything is written. |
| 4 | `MaterialisedRowSource.ReadRowsAsync` ([#65](https://github.com/gitPhate/Hector/issues/65)) | The token is ignored. Cancelling at row 10 of a 200,000-row array: in `Exact` mode the measuring pass still reads every row; in `None` mode the write stops only around row 1,800, when SpreadCheetah flushes. | The token is checked on every row. |
| 5 | `ExcelReader`, dates from 1900-01-01 to 1900-02-28 ([#66](https://github.com/gitPhate/Hector/issues/66)) | Read back **one day early**: 1900-01-15, written correctly as serial 15, comes back as 1900-01-14. `DateTime.FromOADate` counts from 1899-12-30, while Excel's serials below 60 are one day lower. | The date Excel shows. |
| 6 | `ExcelValueMapper.ToCell`, `double` and `float` ([#67](https://github.com/gitPhate/Hector/issues/67)) | `NaN` and infinities are written as `<v>NaN</v>` and `<v>Infinity</v>`: **Excel cannot open the file** (checked for `NaN` and positive infinity). | An empty cell (decision 6). |

## Missing coverage

| Area | Behaviours to cover |
|---|---|
| `GetExcelWorksheet(path)`, `EnumerateExcelWorksheet(path)` | No test today. The rows are read from the file, and the file is released when the enumeration ends (it can be deleted). |
| `GetSheetNames(path)`, `GetSheetNames(stream)` | Names in workbook order, hidden sheets included; non-seekable stream; the caller's stream is left open. |
| Sheet selection | `SheetIndex > 0` reads that sheet, hidden sheets count in the index. Index out of range (negative or too large) and unknown `SheetName`: `ArgumentOutOfRangeException`. |
| Reader, input stream | A stream that is not an Excel file: `NotSupportedException`. The caller's stream is left open. A non-seekable stream leaves no temp file. A sheet with only the header gives an empty array. |
| Reader, `.xls` and `.xlsb` | Each format read from a stream and from a file path gives the expected rows (decision 12). |
| `EnumerateExcelWorksheetAsync` | Cancelling during the enumeration throws `OperationCanceledException`. Stopping early on a non-seekable stream leaves no temp file. |
| Reader, sheet without any cell | `NoHeader`: empty array. `HasHeader` and `SkipHeader`: `NotSupportedException` (decision 10). The file written for an empty source with `CreateHeaderRow = false` reads back as an empty array with `NoHeader`. |
| Reader, dates in early 1900 | 1900-01-01 and 1900-02-28 round-trip to the same date (bug 5); 1900-03-01 too, just past the boundary. |
| Reader, cell conversion | `DateOnly` and `TimeOnly` from numeric, text and date cells; `float`, `long`, `char`; an enum from its numeric value; an enum name in the wrong case goes to the conversion error handler. |
| Round-trip | Every mapped type written and read back gives the same values, nullable `DateOnly` and `TimeOnly` included; same for a class with `[ExcelField]`. Covered today only by the integration class. |
| Writer, integer types | Every integer type is written as a number (bug 1). Without `FormatIntegerValues` no grouping format is applied. |
| Writer, `NaN` and infinities | `double` and `float`: an empty cell (bug 6). |
| Writer, dates Excel cannot show | `default` `DateTime` and `DateOnly`: empty cell. Any other date before 1900, years 1 to 99 included: ISO text, read back as the same date, with its time when it has one (decision 5). |
| Writer, auto-filter | The range covers the header row up to the last column; no filter with `AutoFilterHeader = false` or without a header row. Covered today only by the integration class. |
| Writer, `RowStyle` | Without a header row the numbering starts at 1 on the first data row. Covered today only by the integration class. |
| Writer, hyperlinks | A link in a styled row keeps the fill and bold of the row, with blue underlined text. |
| Writer, destination stream | A non-seekable stream works, both when writing directly and in `Exact` mode over a streamed source. |
| Writer, streamed source in `Exact` mode | Empty source, with and without header. An exception during the write leaves no temp file. |
| Writer, streamed source in every mode | A single-use sequence is enumerated once and all its rows are written. |
| Null arguments | One case per parameter, `ArgumentNullException` with its name (bug 3 and decision 13). Writer methods: `sheetName`, `data`, `sheets`, `columnNames`, `rows`, `stream`, nothing written. Constructors: `options` of `ExcelWriter`; `name`, `data`, `columnNames`, `rows` of the sheets. Reader: `filePath` and `fileStream`, `GetSheetNames` included; the `Enumerate…` methods throw at the call, not at the first read. |
| Writer, cancellation | Array and `DataTable` sources stop at the row where the token is cancelled, in the measuring pass too (bug 4). |
| `ExcelWriter` constructor, `ColumnWidthOptions` | Each rule of decision 9 broken: `ArgumentOutOfRangeException` naming the option. The bounds (widths 0 and 255, `MinWidth = MaxWidth`, `Padding = 0`, `SampleRows = 1`) are accepted. |
| Writer, style cap | Past 4,000 distinct styles, a cell loses its style but keeps its number format, and a link keeps its blue underlined text (decision 7). The two existing `…OverStyleLimit_LeavesCellsUnstyled` tests, `RowStyle` and `CellStyle`, are rewritten on the new cap. |
| `[ExcelField]` with a blank name | With and without an order: the column takes the property name (decision 11). |
| Writer, memory | Streaming 100,000 rows, typed and untyped, in `None`, `Sample` and `Exact` mode, keeps the peak live heap under 4 MB (decision 2). |
| Writer, limits | A column name longer than 32,767 characters throws `InvalidOperationException`. |
| `ExcelColor.FromHex` | No test today. With and without `#`, upper and lower case; null: `ArgumentNullException`; wrong length or non-hex digits: `FormatException`. |

## Weak tests to rewrite

| # | Where | Problem | Fix |
|---|---|---|---|
| A | `ColumnWidthAccumulatorShould` | Tests an internal class for behaviours visible from the writer. `Observe_DoubleValue_MeasuresLikeExcelGeneralFormat` also depends on the machine culture: with `it-IT` the value is measured as `0,3` and compared with `0.3`, and the widths differ. | Move the three tests to `ExcelColumnWidthModesShould`, comparing column widths, with the culture pinned for the double; delete the class (decision 4). |
| B | `ExcelColsXmlRewriterShould.RezipWithColumnWidthsAsync_EmptyWorksheet_WritesInAnyAutoFitMode` | Writes an array, which never reaches the rewriter, so it does not test what it names. | Move to the writer tests, over a streamed source (see *Missing coverage*). |
| C | `ExcelReaderShould.GetExcelWorksheetAsync_NonSeekableStagingFails_PropagatesOriginalError` | Calls `GetSheetNames`, not the method it names. | Rename to `GetSheetNames_…`. |
| D | `ExcelWriterShould.CreateExcelFileAsync_FormatIntegerValues_AppliesGroupingToEveryIntegralType` | Checks only the format, so bug 1 passes. | Check that the cell is numeric and holds the value, too. |
| E | `ReadValueShould` | Named after a private method. Theories mix success and failure under a name that describes only the failure; `ReadValue_NullCellNullableOrReference_ReturnsNull` bundles three types. | Rename the methods to `GetExcelWorksheetAsync_…` and the class after the feature (`ExcelReaderCellConversionShould`); separate success from failure; one case per type. |
| F | `ExcelFieldLayoutShould`: `Resolve_NoAttributes_UsesDeclarationIndexAsOrder`, `Resolve_MixedOrders_FallsBackToDeclarationIndex`, `Resolve_ExcludedProperty_KeepsOrdersOfOthers` | Assert `SortOrder` values, an internal detail. | Assert the resulting columns, their order and the collisions. |
| G | `ExcelFieldLayoutShould`: `Resolve_SomeAttributed_KeepsOnlyAttributedProperties`, `Resolve_GetOnlyProperties_KeepsThemAsColumns` | The first checks a count and an absence; the second bundles two classes. | Assert the exact list; split. |
| H | Invalid layouts, in `ExcelFieldLayoutShould`, `ExcelReaderColumnMappingShould` and `ExcelWriterShould` | The same rules are tested in three places. The reader repeats three of them for each `HeaderMode`, although the layout is validated before the mode is looked at. | The rules stay in `ExcelFieldLayoutShould`; reader and writer keep one test each, proving that an invalid layout fails the call. |
| I | `ExcelReaderShould.GetExcelWorksheetAsync_SheetNameAndIndex_ReadsByNameOrFirstSheet` | Bundles the default sheet and the precedence of the name. | Split. |
| J | `ExcelReaderShould.GetExcelWorksheetAsync_EmptyCells_UsesTypeDefaults` | Field-by-field assertions on a whole row. | `BeEquivalentTo`. |
| K | `ExcelColumnWidthModesShould.CreateExcelFileAsync_NoColumnWidthOptions_LeavesWidthsToExcel` | Also asserts the default value of the options record. | Drop that assertion. |
| L | `ExcelWriterShould.CreateExcelFileAsync_HeaderAndRowBanding_AppliesWithHeaderOnRowOne` | The row without a band is checked with `NotBe(color)`: any other fill passes. | Assert that the cell has no fill. |
| M | `ExcelMultiSheetShould.CreateExcelFileAsync_AutoFitOff_LeavesEverySheetAtDefaultWidth` | Checks `width < 20` instead of the default width. | Assert the default width, as `ExcelColumnWidthModesShould` does. |
| N | `ExcelIntegrationTests` | Large tests bundle many behaviours, most already covered by the unit tests; random `Guid`s; `Path.GetTempFileName()` outside the per-test folder; `…EnumeratesExactlyOnce` checks only that nothing is thrown. | Delete the class; the behaviours only it covers move to the unit classes, one test each (decision 1). |
| O | Shared fixtures | `DateAndTimeRow`, used by the unit tests, is declared in the integration file; `ColouredRow` uses an enum nested in `ReadValueShould`. | Move the row classes shared by several test classes to a `Fixtures/` folder. |
| P | `ExcelReaderColumnMappingShould` | The doc comment points to a file that does not exist. | Remove the reference. |

## Decisions

Numbered after the open decisions raised by the review.

- **(1) `ExcelIntegrationTests` is deleted.** None of its tests needs a database, a service or a credential,
  so by `testing.md` they are unit tests, and the trait kept them out of the default suite. The behaviours
  only it covers move to the unit classes, one test each. No "everything together" test is kept: the option
  combinations that matter have their own tests, and one with about 50 assertions does not say what broke.
  The memory test is handled in decision 2.
- **(2) The memory test moves to the unit suite with 100,000 rows** instead of 1,000,000, and a 4 MB cap
  instead of 32 MB. It protects a documented promise (a streamed export does not buffer the rows). At
  1,000,000 rows its six cases take 19 s, against about 5 s for all the unit tests; a separate trait to run
  by hand was rejected, because without a CI nobody runs it. By the figures in the current test, buffering
  would peak at about 11 MB and streaming at about 0.5 MB; the cap is confirmed during the work by checking
  that the test fails against a writer that buffers. It measures the heap of the whole process, so it has
  its own class in a non-parallel collection, and it writes to the per-test temp folder.
- **(3) `HECTOR_EXCEL_SAMPLES_DIR` is removed**, with `.env.example`, the `DotNetEnv` reference in
  `Hector.Excel.Tests.csproj` and its version in `Directory.Packages.props` (kept if another project uses it
  by then). Only the deleted integration class read it.
- **(4) Tests go through the public API**, with two exceptions. `ExcelColsXmlRewriter` keeps its own tests:
  a marker straddling two reads needs a chosen buffer size, fixed at 80 KB from the public API.
  `ExcelFieldLayout` keeps its own too: it is the single source of a rule shared by reader and writer, and
  its tests assert the resulting columns (rows F to H). `ColumnWidthAccumulatorShould` is deleted (row A).
- **(5) Dates before 1900 are not written as serials.** Today `default(DateTime)` is serial 0 and older dates
  are negative serials: Excel shows `########` for both, and years 1 to 99 throw `OverflowException` in the
  middle of the write. Now `default` `DateTime` and `DateOnly` give an empty cell, which the reader maps back
  to the default (to `null` for a nullable property); any other date before 1900 is written as invariant ISO
  text (`1850-01-01`, with the time when it is not midnight), which the reader already converts. The cost:
  Excel does not sort or filter those cells as dates. Throwing was rejected, because one old date would fail
  a whole export; an empty cell for all of them, because it would lose data silently.
- **(6) `NaN` and infinities are written as an empty cell** (bug 6). They say that the value could not be
  computed, usually after a division by zero, and a report shows that as a blank. Reading the file back gives
  the default (0, or `null` for a nullable property). Text was rejected because it puts words in a column of
  numbers and breaks formulas such as `A2+B2`; throwing, because one cell would fail a whole export.
- **(7) The style cap goes from 256 to 4,000, and past it only the style is dropped.** 256 is a Hector
  safeguard, not a limit of the format: SpreadCheetah has no cap (it wrote 60,000 styles) and Excel's own is
  about 64,000 cell formats. In a probe with a different fill per cell Excel opened 5,000 styles and refused
  60,000. A cap is still needed against a `RowStyle` that returns a new style per row, but 256 is within
  reach of a legitimate `CellStyle`, such as a colour scale. Past the cap the cell is registered with its
  number format and link look only: those entries do not count towards the cap, since they are as few as the
  formats. The docs of `RowStyle` and `CellStyle`, which present 256 as a limit of the sheet, are corrected.
- **(8) `ExcelReaderOptions.DateTimeTypes` is removed.** `DateTime` and `DateTime?` always read numeric cells
  as dates, which is the default today. No other value is useful: without `DateTime` the dates stored as
  numbers become conversion errors, most added types cannot receive a `DateTime`, and `object` would turn
  every number into a date. Breaking only for callers that set it; none in the repo. The existing date
  serial tests already pin the behaviour, so no new test.
- **(9) `ColumnWidthOptions` is validated in the `ExcelWriter` constructor**, whatever the mode:
  `MinWidth`, `MaxWidth` and every value of `ColumnWidths` between 0 and 255 (the limit of SpreadCheetah and
  Excel), `MinWidth <= MaxWidth`, `Padding` finite and not negative, `SampleRows >= 1`; `NaN` is never valid.
  Otherwise `ArgumentOutOfRangeException` with the option name in `ParamName`. Today the result depends on
  the source: with an array SpreadCheetah throws after the write has started, with a streamed source in
  `Exact` mode the value is written as it is (-5 gives a column 9,356 wide in Excel). `SampleRows <= 0`
  measures one row of a streamed source and none of an array.
- **(10) A sheet without any cell gives an empty array with `NoHeader` only.** Today every mode throws, so the
  reader refuses the empty sheet the writer produces for an empty source without a header row. With
  `HasHeader` and `SkipHeader` the error stays: the header the caller expects is missing, usually because
  the file or the sheet is the wrong one, and zero rows would hide it.
- **(11) A blank name in `[ExcelField]` always means the property name**, as `ExcelFieldLayout` documents and
  as `[ExcelField(3)]` already does. Today `[ExcelField(" ")]` throws `NotSupportedException` ("Invalid values
  provided", with no property named) while `[ExcelField(" ", 3)]` falls back. Rejecting blank names in both
  was discarded: it would break classes that work today. `[ExcelField("")]` also becomes the way to mark a
  property as a column without choosing its name or order.
- **(12) `.xls` and `.xlsb` are tested on two small workbooks** saved once from Excel and embedded in the test
  project, both with a header and two rows holding a date and a decimal. From a stream the format is
  recognised by Hector's own code, from a path by Sylvan, so each file is read both ways. The files are
  saved without author or other personal data in their properties.
- **(13) Null arguments throw `ArgumentNullException` across the public API**, with the name of the parameter
  the caller passed. The sheets check in their constructors, so the error comes from where the sheet is
  created; a blank name is still rejected when writing, as today. The `Enumerate…` methods are iterators:
  they check at the call and leave the iteration to a private method. Optional parameters
  (`propertiesToExclude`, `worksheet`, the reader options) still accept null.
- **(14) Only the tests that need isolation run alone.** Today `parallelizeTestCollections: false` makes the
  whole project sequential. `xunit.runner.json`, which sets nothing else, is deleted with its entry in
  `Hector.Excel.Tests.csproj`. Two groups stay in collections with `DisableParallelization = true`: the
  memory test (decision 2), which measures the heap of the process, and the tests that check that no temp
  file is left, which redirect `TMP` and `TEMP` for the whole process. The second group is
  `ExcelWriterCancellationShould` plus the new ones: reader on a non-seekable stream, and a failed write in
  `Exact` mode. The gain is small now (the unit tests take about 5 s); the point is to state which tests
  need isolation.

## Acceptance criteria

- Bugs 1 to 6 are fixed, each in the same commit as the tests that expose it; they close #62 to #67.
- Every behaviour in *Missing coverage* has a test, and every weak test (A to P) is handled as stated.
- Decisions 1 to 14 are implemented, each with the tests that pin it where behaviour changes.
- The suite is green over several consecutive runs with parallel collections (decision 14).
- `dotnet test src/Hector.Excel.Tests` is green, with an `it-IT` machine culture too.
