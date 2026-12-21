# 06. Hector.PDF

Tests: `src/Hector.PDF.Tests` (`PDFMergeHelperShould`, `PDFRegenHelperShould`, `PDFTextHelperShould`, 58 tests, green).

## Verdict

The suite is good: tests assert outcomes (page widths as an order fingerprint, link URIs, extracted text,
files on disk), and failure paths are covered (no sources, invalid PDF, faulted task instead of a
synchronous throw, no file left behind, overwrite, streams left open). Merge and Text run every overload
through a `Theory` with a dispatcher.

The gaps: page **content** is never checked after a merge or a regeneration, some per-overload guarantees
are pinned on one overload only, and a missing path has no test. Checking that case exposed **one bug**:
the path overloads disagree on the exception. The rest is weak or duplicated tests, and one dead package
reference in the library.

## Bugs to fix

Fixed together with the test that exposes it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | Path overloads: `PDFMergeHelper.MergePDFFiles(string[])` (and the two `MergePDFFilesAsync(string[], …)` that call it), `PDFTextHelper.ExtractPageTexts(string)`, `PDFTextHelper.ExtractText(string)` | The exception comes from PdfPig and differs by helper. Merge: `FileNotFoundException` for a missing file, `DirectoryNotFoundException` for a missing folder. Text: `InvalidOperationException("No file exists at: <path>")` for both (checked on PdfPig 0.1.16). | Hector checks `File.Exists` on every path before calling PdfPig and throws `FileNotFoundException` with the path in `FileName` and in the message, for a missing file and a missing folder alike. Merge reports the first missing path. |

## Missing coverage

Each behaviour holds for every overload of the method: the three sources (stream, path, bytes) and, for
the async methods, both destinations (stream, file), unless the row names one.

| Area | Behaviours to cover |
|---|---|
| `PDFRegenHelper.RegeneratePDFAsync` | The text of each page survives the regeneration (today only page widths and annotations are checked, so blank pages with the same media box would pass). |
| `PDFMergeHelper.MergePDFFiles` / `MergePDFFilesAsync` | The text of each source page survives the merge, in source order. |
| `PDFMergeHelper`, path sources | Every source file is released after the merge (it can be deleted), as `PDFTextHelper` already pins. |
| `PDFMergeHelper.MergePDFFilesAsync`, stream sources | The source streams are left open (today pinned for the synchronous `MergePDFFiles(Stream[])` only). |
| `PDFMergeHelper.MergePDFFilesAsync`, file destination | An invalid source gives a faulted task and creates no file (today pinned for "no sources" only). |
| Path overloads of `PDFMergeHelper` and `PDFTextHelper` | Missing file and missing folder: `FileNotFoundException` with the path in `FileName` (bug 1). |
| `PDFTextHelper.ExtractText` | An empty page between two pages is kept: `["A", "", "B"]` gives `"A" + NL + NL + "B"`. |
| `PDFTextHelper.ExtractPageTexts` | Two lines on one page come back in content order, on separate lines. The assertion tolerates the line separator (PdfPig emits `\r\n`): it checks the lines and their order, not the exact string. |

## Weak tests to rewrite

| # | Where | Problem | Fix |
|---|---|---|---|
| A | `PDFRegenHelperShould` | `InvalidPdf…_ThrowsPdfDocumentFormatException` and `InvalidPdf…_ReturnsFaultedTask` pin the same behaviour: the faulted-task test already asserts the exception type. | One test per scenario: faulted task with `PdfDocumentFormatException`, plus `output.Length == 0` for the stream destination. |
| B | `PDFRegenHelperShould` | Near-identical `Fact` pairs, one per overload, instead of the dispatcher `Theory` used by Merge and Text. | `Theory` over a `RegenOutput { Stream, Bytes }` enum with a dispatcher, one test per scenario. |
| C | `RegeneratePDFAsync_DuplicatedPages_StoresIdenticalObjectsOnce` | The name describes the implementation (`PdfWriterType.ObjectInMemoryDedup`); the assertion checks the behaviour (smaller output). Fully qualified namespaces inline. | Rename to `RegeneratePDFAsync_DuplicatedPages_ReturnsSmallerDocument`; `using` directives instead of inline namespaces. |
| D | `PDFTextHelperShould` | Uses `Path.GetTempFileName()` with a manual delete instead of the per-test temp folder deleted on dispose (`testing.md`). | Per-test temp folder created in the constructor and deleted in `Dispose`, as in `PDFMergeHelperShould`. |
| E | `PDFMergeHelperShould` | Names start with `Merge_` / `MergeAsync_`, but the methods under test are `MergePDFFiles` / `MergePDFFilesAsync` (`Method_Scenario_Expected`). | Rename to `MergePDFFiles_…` / `MergePDFFilesAsync_…`. |
| F | `PDFTextHelperShould` | The source dispatcher takes strings (`"stream"`, `"path"`, `"bytes"`): a typo falls silently into the `default` branch. Merge uses an enum. | Use the `SourceKind { Streams, Paths, Bytes }` enum, as Merge does. |
| G | `PDFTextHelperShould` | `…_StreamInput_LeavesStreamOpen` and `…_PathInput_ReleasesFile` are duplicated `Fact`s for `ExtractPageTexts` and `ExtractText`. | One `Theory` per guarantee, over the two methods. |

## Library change

- Remove the `Microsoft.Extensions.DependencyInjection.Abstractions` package reference from
  `Hector.PDF.csproj`: no file in the library uses it. Consumers that got it transitively through
  `Hector.PDF` must reference it themselves.

## Decisions

- **Exceptions from PdfPig are pinned.** The invalid-PDF tests (`PdfDocumentFormatException`) and the
  no-sources tests (`InvalidOperationException`) stay: `testing.md` asks for failure paths on invalid
  input and empty sets, and a thrown exception is what the caller sees, wherever it is raised.
- **Missing path: Hector owns the exception** (bug 1) instead of passing PdfPig's through, so one error
  gives one exception type across helpers and PdfPig versions. Breaking only for callers catching
  `InvalidOperationException` from `PDFTextHelper`; none in the repo.
- **Line order on a page is pinned**: `ContentOrderTextExtractor` is a deliberate choice, and replacing it
  would change what the caller receives. The separator is not pinned, it belongs to PdfPig.

## Acceptance criteria

- Bug 1 is fixed in the same commit as the tests that expose it.
- Every behaviour in *Missing coverage* has a test, and every weak test (A to G) is rewritten.
- `Hector.PDF.csproj` no longer references `Microsoft.Extensions.DependencyInjection.Abstractions`.
- `dotnet test src/Hector.PDF.Tests` is green.
