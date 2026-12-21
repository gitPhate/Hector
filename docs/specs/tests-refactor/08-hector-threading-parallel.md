# 08. Hector.Threading: Parallel

Code: `src/Hector.Threading/Parallel` (`ParallelLockManager<TKey>`, `ParallelHelper`, `ForEachAsyncHelper`).
Tests: `src/Hector.Threading.Tests/Parallel/ParallelTests.cs`.

## Verdict

Two public classes with behaviour: `ParallelLockManager<TKey>`, a per-key async lock, and `ParallelHelper`,
which runs a function over an array with bounded parallelism and collects the results per item.
`ForEachAsyncHelper` is an internal wrapper over `Parallel.ForEachAsync`, covered through `ParallelHelper`.
No code outside `Hector.Threading` uses these classes.

The existing tests are green but weak: the lock test passes without any lock, and the `ParallelHelper`
tests check counts instead of the results. The review found **three bugs** in `ParallelLockManager`: bugs 1
and 2 break mutual exclusion and were confirmed by running a probe against the current code; bug 3 is a
leak, from reading the code.

## Bugs to fix

Each one is fixed together with the tests that expose it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `ParallelLockManager.ExecuteLockedCallAsync`, timeout ([#58](https://github.com/gitPhate/Hector/issues/58)) | The `bool` returned by `WaitAsync(timeout, ct)` is ignored: when the wait times out, the action **runs anyway, without the lock**. The `finally` then releases a lock the call never took, so the call actually holding it fails with `SemaphoreFullException` on its own `Release`. | A timed-out wait throws `TimeoutException`; the action is not invoked and nothing is released. |
| 2 | `ParallelLockManager.ExecuteLockedCallAsync`, cancellation ([#59](https://github.com/gitPhate/Hector/issues/59)) | When `WaitAsync` throws `OperationCanceledException`, the `finally` still releases. The semaphore goes back to 1 while the lock is held, so a third call enters concurrently with the holder; later releases throw `SemaphoreFullException`. | The wait is outside the `try`: the cancelled call throws `OperationCanceledException`, releases nothing, and the lock stays exclusive. |
| 3 | `ParallelLockManager._keyLocks` ([#60](https://github.com/gitPhate/Hector/issues/60)) | `GetOrAdd` creates a `SemaphoreSlim` per key and nothing ever removes it: memory grows with every distinct key ever locked (typically entity IDs, unbounded). | A key is tracked only while a call holds or waits on it; when the last such call ends (success, exception, timeout or cancellation) its entry is removed. |

Fix shape for bugs 1 and 2: `if (!await lockItem.WaitAsync(...)) throw new TimeoutException(...);` then
`try { return await action(); } finally { lockItem.Release(); }`.

Fix shape for bug 3: each key maps to an entry `{ SemaphoreSlim Semaphore, int Users }`. Before waiting,
the call gets or creates the entry and increments `Users`; after the release, or after a timed-out or
cancelled wait, it decrements `Users` and removes the entry when it reaches 0. Get-or-create plus
increment, and decrement plus removal, run under one short lock on the dictionary: with
`ConcurrentDictionary` alone, a `GetOrAdd` racing a removal would hand out a semaphore no longer in the
dictionary, and two calls on the same key would enter together. The removed semaphore is disposed.
`ParallelLockManager` exposes `internal int TrackedKeyCount` (number of tracked keys) for the tests;
`Hector.Threading.csproj` gets `<InternalsVisibleTo Include="Hector.Threading.Tests" />`, as
`Hector.Excel` does.

## Missing coverage

| Area | Behaviours to cover |
|---|---|
| `ExecuteLockedCallAsync`, result | Returns the action's result. |
| `ExecuteLockedCallAsync`, exclusion | Calls on the same key never overlap: actions wait on a gate and record the peak of concurrent executions, which is 1. |
| `ExecuteLockedCallAsync`, independence | A call on key B completes while key A is held. |
| `ExecuteLockedCallAsync`, failing action | The action's exception propagates, and the next call on the same key acquires the lock. |
| `ExecuteLockedCallAsync`, timeout | While the key is held, a call with a short timeout throws `TimeoutException`, its action is not invoked, and the holder completes normally (bug 1). Same through the `int timeoutSeconds` overload. |
| `ExecuteLockedCallAsync`, cancellation | While the key is held, a call with a cancelled token throws `OperationCanceledException`; a following call still waits for the holder (bug 2). |
| `ExecuteLockedCallAsync`, timeout arguments | `TimeSpan.Zero` on a held key throws `TimeoutException` at once; on a free key the action runs. A negative `timeout` other than `Timeout.InfiniteTimeSpan` throws `ArgumentOutOfRangeException` (`ParamName = timeout`); a negative `timeoutSeconds` throws `ArgumentOutOfRangeException` (`ParamName = timeoutSeconds`). In both cases the action is not invoked and `TrackedKeyCount` stays 0. |
| Concurrency per key | With `maxConcurrencyPerKey = 3`, the peak of concurrent actions on one key is 3, never more. `maxConcurrencyPerKey` of 0 or negative throws `ArgumentOutOfRangeException` from the constructor, with `ParamName = maxConcurrencyPerKey`. |
| `Dispose` | A call after `Dispose` throws `ObjectDisposedException` and its action is not invoked, on a key seen before and on a new one alike. `Dispose` while one call holds a key and another waits on it: both complete normally, in order, with no exception from `Release`. A second `Dispose` does not throw. |
| Key cleanup | `TrackedKeyCount` is 0 after calls on several keys have ended, one test per outcome: success, action exception, timeout, cancellation. It is 1 while a key is held and another call waits on it. A key reused after its entry was removed, with a second call arriving meanwhile, still never runs two actions at once (bug 3). |
| `DoInParallelCollectingResultsAsync` (func overload) | Returns one entry per model, each mapped to that model's own result (`BeEquivalentTo` on the whole dictionary). Empty input: empty dictionary. A throwing function: the exception propagates. |
| `DoInParallelCollectingResultsAsync` (dictionary overload) | Returns what the action wrote into the dictionary (`BeEquivalentTo`). |
| `DoInParallelCollectingResultsAsync`, parallelism | The peak of concurrent bodies never exceeds `degreeOfParallelism`. |
| `DoInParallelCollectingResultsAsync`, arguments | `null` models or function: `ArgumentNullException` with the parameter name, one test per parameter and overload. `degreeOfParallelism` of `0` or `-2`: `ArgumentOutOfRangeException` (`ParamName = degreeOfParallelism`) thrown synchronously, before any task is returned, and the function is never invoked; both overloads. |
| `DoInParallelCollectingResultsAsync`, unlimited | `degreeOfParallelism = -1` processes every model. |
| `DoInParallelCollectingResultsAsync`, duplicates | Models `[1, 1, 2]`: the function is invoked twice, once per distinct model, and the result holds keys `1` and `2`; both overloads. |

## Weak tests

`ParallelTests` covers two classes in one: it is split into `ParallelLockManagerTests` and
`ParallelHelperTests`.

| Test | Problem | Action |
|---|---|---|
| `ExecuteLockedCallAsync_ConcurrentCallsOnSharedKeys_SerializesAccess` | Passes without any lock: the loop is sequential and the action synchronous, so calls never contend. | Rewrite with overlapping async actions (see *exclusion*). |
| `DoInParallelColletingResultsAsync_FuncReturnsResults_CollectsResultPerModel` | Every model returns `[1, 2]` and only counts are checked, so results mapped to the wrong model pass. | Replace with one `BeEquivalentTo` test per overload. |
| `DoInParallelColletingResultsAsync_AsyncLambda_CollectsResultPerModel` | Overlaps the previous one; checks one key only. | Merged into the func-overload test. |
| `DoInParallelColletingResultsAsync_ActionWithDictionary_CollectsResultPerModel` | Checks one key only. | Rewrite with `BeEquivalentTo`. |
| `DoInParallelColletingResultsAsync_NullArguments_ThrowsArgumentNullException` | Bundles four cases. | Split. |
| `ParallelHelper_Declaration_IsStaticClass` | Tests a declaration by reflection, not a behaviour; the compiler already enforces it. | Delete. |

`DoInParallelColletingResultsAsync_FuncThrows_PropagatesException` stays, renamed after the method
(decision 7). The new tests use the new method name.

## Decisions

Numbered after the open decisions raised by the review.

- **(1) Semaphores are removed when unused** instead of documenting the growth: the keys of a per-key
  lock are typically entity IDs, so the growth is unbounded and is a leak in a general utility. The cost
  is one short lock per acquire and per release, negligible next to the semaphore wait. Recorded as
  bug 3.
- **(1) Cleanup is tested through `internal TrackedKeyCount`**: from the outside a removed semaphore and a
  kept one behave the same, so the cleanup can only be observed on internal state; here that state is the
  behaviour (`testing.md`). A behavioural test (exclusion holds across removal and re-creation) covers
  the race on top of it.
- **(2) `(initialCount, maxCount)` becomes one `maxConcurrencyPerKey = 1`**, validated in the constructor
  (`ArgumentOutOfRangeException` when `< 1`); each semaphore is `new SemaphoreSlim(n, n)`. Today
  `maxCount` has no effect (every acquire is paired with one release, so permits never exceed
  `initialCount`), the parameters are validated only on the first call, and `initialCount = 0` makes
  every call wait until the timeout. Breaking for callers passing two arguments; none in the repo, so no
  `[Obsolete]` overload is kept.
- **(3) `timeout = null` means wait forever** (`Timeout.InfiniteTimeSpan`) instead of a hidden 30 seconds:
  the .NET convention for locks (`lock`, `SemaphoreSlim.WaitAsync()`), and what callers have observed so
  far, since bug 1 let a timed-out call run anyway. Keeping 30 seconds would make the bug 1 fix start
  throwing `TimeoutException` on long waits that work today. The signature stays `TimeSpan? timeout = null`;
  a caller wanting a bound passes a timeout or a token. Not pinned by a test: telling "infinite" from
  "30 seconds" would need a real wait longer than 30 seconds (`SemaphoreSlim` takes no `TimeProvider`),
  and the change is a one-line default.
- **(3) Timeouts are validated on entry**, before the key is tracked, so an invalid argument never has to
  undo the bug 3 reference count: a negative `timeout` other than `Timeout.InfiniteTimeSpan`, or a negative
  `timeoutSeconds`, throws `ArgumentOutOfRangeException` naming the caller's parameter (today the `int`
  overload's error names `timeout`). The `int` overload has no "infinite" value: pass `null` instead.
  `TimeSpan.Zero` stays valid as a try-acquire.
- **(4) `Dispose` rejects new calls and lets running ones finish.** Today a key seen before throws
  `ObjectDisposedException` after `Dispose` while a new key works, and a `Dispose` during a held lock makes
  the holder throw on `Release`. Now `Dispose` only sets a flag and is idempotent: every later call throws
  `ObjectDisposedException` before touching the dictionary; calls already holding or waiting complete
  normally, and each semaphore is disposed by its last user (bug 3). Waking waiters with
  `ObjectDisposedException` was rejected: it needs an internal token linked to each caller's, and fails a
  call that was waiting legitimately. Dropping `IDisposable` (nothing to free: `SemaphoreSlim` allocates
  only when `AvailableWaitHandle` is read, which never happens here) was rejected as breaking for `using`
  callers.
- **(5) `degreeOfParallelism` is validated synchronously, `-1` means unlimited.** Both public overloads
  check it next to the null checks: `0` or `< -1` throws `ArgumentOutOfRangeException`
  (`ParamName = degreeOfParallelism`). Today the error surfaces only inside the task and names
  `concurrencyLevel`, a `ConcurrentDictionary` parameter the caller never saw. `-1` follows
  `ParallelOptions.MaxDegreeOfParallelism` and is documented; it works today only because
  `ConcurrentDictionary` also accepts `-1`. The result dictionary uses the default constructor, so it no
  longer depends on `degreeOfParallelism`.
- **(6) Duplicate models run once (`Distinct()`, default equality comparer, the dictionary's own).** The
  result is keyed by model, so the caller means one result per model; today a duplicate runs the function
  twice and keeps one result, which one depending on scheduling. The only visible change: a function with
  side effects runs them once per distinct model instead of once per occurrence. Throwing
  `ArgumentException` was rejected: it pushes the de-duplication onto every caller for no gain.
- **(7) `DoInParallelColletingResultsAsync` is renamed to `DoInParallelCollectingResultsAsync`**, both
  overloads, with no `[Obsolete]` alias: no caller in the repo, as for `ClearAsync` → `Clear()` in
  [07](07-hector-threading-caching.md) and `maxConcurrencyPerKey` above. This spec already uses the new
  name, except for the names of the existing tests.
- **(8) `ForEachAsyncHelper` is deleted**; `ParallelHelper` calls `Parallel.ForEachAsync` directly. The
  wrapper dates from the `netstandard2.0` target, where `Parallel.ForEachAsync` did not exist; since the
  libraries target `net10.0` only ([ADR 0001](../../adr/0001-target-net10-only.md)) it only adapts `Task`
  to `ValueTask` and repeats null checks already done by `ParallelHelper`. No behaviour changes, so no
  test; one clean-up commit of its own.

## Acceptance criteria

- `ParallelTests` is replaced by `ParallelLockManagerTests` and `ParallelHelperTests`.
- Every behaviour in *Missing coverage* has a test; every test in *Weak tests* is handled as stated.
- Bugs 1 to 3 are fixed, each in the same commit as the tests that expose it; bugs 1 to 3 close #58 to #60.
- Decisions 2 to 7 are implemented, each with the tests that pin it; `Hector.Threading.csproj` has
  `<InternalsVisibleTo Include="Hector.Threading.Tests" />`.
- `ForEachAsyncHelper.cs` is gone (decision 8).
- `dotnet test src/Hector.Threading.Tests` is green.
