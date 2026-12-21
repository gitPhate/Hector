# 01. Hector (core library)

Tests: `src/Hector.Tests`.

## Verdict

The tests cover the happy paths. They miss many failure paths, several classes have no tests at all,
and a number of tests are weak. The review found **five bugs** in the library, none exposed by the
existing tests, and a few behaviours that need a product decision.

## Bugs to fix

Each one is fixed together with the tests that expose it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `TimeExtensionMethods.Hours`, `Days` (int and double overloads) | Call `TimeSpan.FromMinutes`: `2.Hours()` is 2 minutes | `FromHours`, `FromDays`. The class has no tests. |
| 2 | `BitArrayExtensionMethods.ToMaxSignificantBits` | Throws `ArgumentOutOfRangeException` when the length is not a multiple of 32 (e.g. 40 bits, bit 10 set) | Bound the inner loop by the array length |
| 3 | `LZWHelper.Compress("")` | Throws `FormatException`, because the maximum significant bit is -1 | Empty string round-trips |
| 4 | `DictionaryExtensionMethods.MergeLeft` with several dictionaries | Checks the original dictionary instead of the one being built, so the last source wins on a key that is not in the start dictionary | The first dictionary that has the key wins |
| 5 | `ProcessHelper.RunUserInteractiveProcessAsync` with a non-empty `stdInCmdList` | Sets `RedirectStandardInput = true` together with `UseShellExecute = true`, so `Process.Start` throws `InvalidOperationException` before the process starts | Reject the combination up front with `ArgumentException` (parameter `stdInCmdList`), keeping the signature. Confirmed by a test. |

## Missing coverage

Behaviours to pin. "Failure paths" means invalid and null input, empty input, and conflicting data.

| Area | Behaviours to cover |
|---|---|
| `AssertsExtensionMethods` | `GetTextOrThrow` with an empty string (the contract is "null or empty", only `null` is tested). The `GetValidatedOrThrow` exception message (the `CallerMemberName`). |
| `AsyncLazy`, `Singleton` | Factory runs once and only on first `Value` access, also under concurrent access. A failed task rethrows on every `await` without re-running the factory. `Singleton.Instance` is the same object on every access, one instance per type. Generic and non-generic `AsyncLazy`. `AsyncLazy` now lives in `src/Hector.Threading` (namespace `Hector.Threading`), its tests in `src/Hector.Threading.Tests/AsyncLazyTests.cs` (#57). |
| `TimeExtensionMethods` | Every method, all overloads. |
| `TasksExtensionMethods` | `WhenAllAsync` (including a null input and a task that faults), `AsResultTask`, `AsValueTask`. |
| `BitArrayExtensionMethods` | `GetCardinality`, `IndexOfMaxSignificantBit`, `ToMaxSignificantBits`, `ToByteArray`, `ToIntArray`, `ToArray`. Edge cases at 0, 32 and 33 bits, lengths that are not a multiple of 32, empty array. This is the riskiest untested logic. |
| `HashHelper` | `ComputeGenericHash` with a custom encoding, in addition to the known-value tests that exist. |
| `GZipHelper` | Stream and byte overloads, round trip on empty, non-ASCII and large input, invalid input to decompress. |
| `LZ77Helper` | `CompressBytes`, `DecompressBytes`, `windowLength`, in addition to the string round trip. |
| `LZWHelper`, `NoisyEncryptor` | Empty and non-ASCII input, corrupt input to `Decode`, `Encode` with strength 0, noise and invalid characters. |
| `AsyncRefillEnumerator` | Sequential order, `windowSize` passed to the factory, refill when the window is exhausted, factory returning an empty array (`InvalidOperationException`, "Unable to generate more values"), factory that throws. Now lives in `src/Hector.Threading/Collections` (namespace `Hector.Threading.Collections`), its tests in `src/Hector.Threading.Tests/Collections/AsyncRefillEnumeratorTests.cs` (#57). |
| `Bictionary` | Missing key returns the default or the default passed in, for keys and values. Duplicate values or keys throw `ArgumentException`. Tuple-enumerable constructor, including a null input. Independence from the source dictionary. |
| `EnumeratorWrapper` | `NextValue`, `SafeNextValue`, `GetRangeValues` (also zero elements), `Dispose`. |
| `FuncEqualityComparer` | `Create`, `nullValuesEqual: false`, null items, hash consistent with `Equals`, use in a `HashSet`. |
| `CollectionsExtensionMethods` | `Split` with `chunkSize <= 0`, with a remainder (5 items in chunks of 2) and on empty input. `GetRange`. Null handling in `ForEach`. `IsIn` negative cases. |
| `DictionaryExtensionMethods` | Missing keys and a null key list in `GetValues`. `MergeLeft` and `MergeRight` with several dictionaries, inputs left unmodified, comparer kept. |
| `StringsExtensionMethods` | `ToHexString` upper and lower case. `ToNumber<T>` with culture and `NumberStyles`. Whitespace-only input for the blank checks. |
| `MiscExtensionMethods` | `TryConvertTo` (both overloads). `ConvertTo` with null or `DBNull` (throws), with an invalid conversion, with a format provider, and the converted values. `ToEnum` with `failureValue`. |
| `IOExtensionMethods` | `HasNetworkDrive`. `IsAbsolutePath` with `C:`, `\`, `\\server`, invalid characters. `CombinePaths` with blank segments. |
| `IOHelper` | A path that does not exist. |
| `ProcessHelper` | `stdInCmdList`, `workingDirectory`, stderr output, timeout, application that does not exist. `TryKillAllRunningProcessesByNameAsync`. `RunUserInteractiveProcessAsync`: the `stdInCmdList` failure path (bug 5), which fails before any window opens and so stays hermetic. The success path opens a real window and stays untested. |

## Weak tests to rewrite

- **Shuffle** (`Shuffle_Sequence_ChangesOrder`, `Shuffle_Text_ChangesOrder`): assert the order changed, which is flaky because a shuffle can return the original order. Assert the result is a permutation of the input, and that a seeded `Random` gives a stable order.
- **`SafeSubstring`**: only asserts `NotBeNull`. `"test".SafeSubstring(3, 2)` is never checked against `"t"`. Assert the exact values.
- **`ToNullIfBlank`**: no case for a non-blank string, none for whitespace-only input.
- **`Split`**: only checks that every chunk has size 2. Check the content and the remainder.
- **`ForEach` with index**: ignores the index (`(x, i) => x.Value = 0`), so a wrong index passes.
- **`IsIn`**: positive cases only.
- **`WriteStreamAsync`**: asserts `Length > 0`. Assert the content and that `Position == 0`.
- **`ConvertTo`**: checks the result type, not the value.
- **`EnumeratorWrapperTests`**: one test with several behaviours, and a name that does not follow `Method_Scenario_Expected`. Split it per behaviour.
- **`IOHelperTests.GetDirectoryName`**: hard-codes `C:\`, so it is Windows-only. Use per-test temp folders.
- **`IOHelperTests.DeleteFolders`**: one test with three scenarios, and it does not pin that files are left alone by default. Split it per behaviour.
- **`ProcessHelperTests`**: `DetectRunningProcess("system")` depends on the OS. `output.Contains(...).Should().BeTrue()` should be `output.Should().Contain(...)`. Use the current process as the detectable process.
- **`CompressionTests.cs`, `CryptographyTests.cs`**: break the "one class per class under test" rule, and round-trip only two plain ASCII inputs. Split into `GZipHelperTests`, `LZ77HelperTests`, `LZWHelperTests`, `HashHelperTests`, `NoisyEncryptorTests`.

- **Naming (second review pass)**: `AssertExtensionMethodsTests` names have four segments (e.g. `GetNonNullOrThrow_Class_Null_ThrowsWithExplicitParamName`) and `AsyncRefillEnumeratorTests.GetNextValueAsync_FactoryReceivesWindowSize` has two. Bring them to `Method_Scenario_Expected`.
- **`AssertExtensionMethodsTests.cs`**: the file and class name do not match the class under test, `AssertsExtensionMethods`. Rename to `AssertsExtensionMethodsTests`.
- **Branching theories**: `GetValidatedOrThrow_PredicateHoldsOrNot_...`, `GetTextOrThrow_NullOrText_...` and `ToNumber_InputAndType_...` use `if`/`else` inside a `[Theory]` to mix two behaviours. Split each into a success test and a failure test.
- **`NoisyEncryptor.Encode_WithNoise_AddsSymbolsWithoutBreakingDecode`**: never calls `Decode`. Either decode in the test or rename it to what it asserts.

Already good, to keep: the coverage of `AssertExtensionMethodsTests` (null, non-null, struct, class and factory overloads, parameter name checked; only its names and file name change), the `HashHelper` known-value tests.

## Refactors

- **`TryConvertTo` / `ConvertTo`**: the two duplicate the nullable handling, the "same type" shortcut and the conversion. `TryConvertTo` must delegate to `ConvertTo` inside a try/catch, keeping null and `DBNull` outside the try so the common failure does not throw. Both overloads of `TryConvertTo` gain an optional `IFormatProvider? provider = null` after the `out` parameter, like `ConvertTo`, so existing callers still compile.

## Improvements to bring in from the CodeReleaser project

The CodeReleaser project (`Infrastructure/ProcessHelper.cs`, `Infrastructure/IOHelper.cs`) has improved
versions of `ProcessHelper` and `IOHelper`. Bring in the behaviour, without the `ILogger` dependency
(Hector has no logging dependency).

`ProcessHelper`:

- **Timeout kills the process.** `RunAsync` on timeout terminates the process and its whole tree, and throws `TimeoutException` (today the process stays alive and the exception is `OperationCanceledException`). A test checks the process is gone.
- **`ProcessResult(Output, Error, ExitCode)`** replaces the `(output, error)` tuple as the return type of `RunAsync` and `RunUserInteractiveProcessAsync`. A two-element `Deconstruct(output, error)` keeps `(output, error) = await ...` compiling. Callers that name the tuple type explicitly must move to `ProcessResult`: note it as a breaking change.
- **`RunUserInteractiveProcessAsync`**: infinite default timeout, nullable `workingDirectory`, keeps the `timeoutInMs` parameter.
- **`TryKillAllRunningProcessesByNameAsync`**: default timeout 5000 ms (today `timeoutInMs ?? 5`, 5 ms, a typo). The kill includes the process tree. A process that already exited is not a failure.
- `DetectRunningProcess` keeps the Hector version (case-insensitive).

`IOHelper`:

- `FindFilesInDirectoryTree`: searches the folder, then its parents.
- `MatchStringInFileAsync`: case-insensitive search in a file, with `revertBooleanLogic`.
- `IsAbsolutePath` is not ported: Hector already has it as an extension method.

## Open decisions

Behaviours that look wrong but need a product call. Do not pin them in a test and do not change them
until decided.

| Behaviour | Question |
|---|---|
| `WriteStreamAsync` with UTF-8 writes the BOM (`EF BB BF`) at the start of the stream | Keep, or write without BOM? Until decided, test by reading the text back with `StreamReader`, which skips the BOM. |
| `HasNetworkDrive` with a UNC path throws `ArgumentException` | Return `false` instead? |
| `ProcessHelper` strips the last newline of stderr by comparing the last 2 characters with `"\n"`, which does not work on Linux | Make it platform-independent? |
| `FindFilesInDirectoryTree` stops before the disk root, so files in the root are never found | Intended? |
| `ProcessHelperTests` use `cmd.exe` and `ping.exe`, so they are Windows-only | Accept, or make the suite cross-platform? |

### Decided

- **`GZipHelper.CompressAsync` / `DecompressAsync`**: leave the caller's streams open (`GZipStream` with `leaveOpen: true`), as `WriteStreamAsync` does. The GZip footer is still written when the `GZipStream` is disposed. Callers that relied on the helper closing their stream must now dispose it. Tests: both streams stay open, and the compressed output is complete.
- **`CollectionsExtensionMethods.AsArray(size: 0)`**: returns an empty array instead of throwing `IndexOutOfRangeException`.
- **`LZWHelper` with characters above 255** (e.g. `€`): `Compress` throws `ArgumentException` (parameter `input`) instead of the accidental `KeyNotFoundException`. The format stays unchanged, so data already compressed still decompresses. The dictionary starts with one entry per byte value, so the helper only handles Latin-1; UTF-8 conversion or a 65536-entry dictionary would both break existing data. Tests: characters above 255 throw, U+00FF still round-trips.
- **`RunUserInteractiveProcessAsync` with `stdInCmdList`** (bug 5): reject with `ArgumentException` instead of dropping the parameter, so the signature does not change for callers. Passing stdin commands cannot work with `UseShellExecute = true`.
- **`IndexOfMaxSignificantBit`** returned the position inside the 32-bit word, not the index in the whole array (40 bits with only bit 40 set gave 8). It must return the index of the highest set bit in the whole `BitArray`, or -1 if no bit is set. `ToMaxSignificantBits` keeps the per-word behaviour, because `LZWHelper` uses its `out maxSignificantBit` as the width of each 32-bit block and stores it in one byte. Move the per-word logic to a private helper used only by `ToMaxSignificantBits`, and document it. Test `IndexOfMaxSignificantBit` on several words (bits 31, 32, 40, 63, 95), on lengths that are not a multiple of 32, and on an empty array; add a test that pins the per-word behaviour of `ToMaxSignificantBits`.

## Acceptance criteria

- Every behaviour in *Missing coverage* has a test; every test in *Weak tests to rewrite* is rewritten or split.
- The five bugs are fixed, each with a test that fails on the old code.
- No test depends on the machine (hard-coded drive letters, the OS process list, other processes with the same name) or on randomness.
- `dotnet test src/Hector.Tests --filter-not-trait "Category=Integration"` is green and stable over repeated runs, in particular the process kill tests.
- Test classes follow the layout and naming rules of `docs/architecture/testing.md`.
