# 07. Hector.Threading: Caching

Code: `src/Hector.Threading/Caching` (`MemoryCache<TKey, TValue>`, `CacheChannel`, `CacheItem`).
Tests: `src/Hector.Threading.Tests/Caching/MemoryCacheTests.cs`.
Card: [#56](https://github.com/gitPhate/Hector/issues/56).

## Verdict

`MemoryCache` is a standalone in-memory cache whose main feature is `GetOrCreateAsync`: create the value
on the fly when the key is missing, running the factory once per key even under concurrent calls. The
idea is sound, but the implementation reaches it through a channel and a consumer per key, torn down
periodically, and most of the bugs come from that machinery. No code outside `Hector.Threading` uses the
class, so its internals can change freely.

## Design change

This library is an exception to the "minimal source changes" and "a weak test is rewritten, not
patched" flow in the [README](README.md): `MemoryCache.cs`, `CacheChannel.cs`, `CacheItem.cs` and
`MemoryCacheTests.cs` are deleted and written again from this spec, because fixing the channel design
one bug at a time costs more code for weaker guarantees, and almost every old test touches an API or a
timing that changes. The old code stays in git history.

- **Two dictionaries: values and in-flight operations**, as `HybridCache` does
  (`_currentOperations` in `DefaultHybridCache`).
  - `_entries: ConcurrentDictionary<TKey, Entry>` holds only values whose factory has succeeded (or that
    were added with `TryAdd`). Every synchronous member reads this one.
  - `_inFlight: ConcurrentDictionary<TKey, AsyncLazy<TValue>>` holds the running factories.
- **Single-flight on `AsyncLazy<T>`.** `GetOrCreateAsync` checks `_entries` first; on a miss it joins or
  starts the flight with `_inFlight.GetOrAdd`, so the factory runs once per key and concurrent callers
  await the same task. On success the flight promotes its value into `_entries` and removes itself from
  `_inFlight` with `TryRemove(KeyValuePair)`, in that order, so a caller arriving in between finds the
  value in one of the two. `CacheChannel` and the per-key channel pool are removed.
- **The factory starts asynchronously**: the `AsyncLazy` runs
  `async () => { await Task.Yield(); return await factory(ct); }`. `Lazy.Value` returns a task at once,
  so no caller blocks a thread on the `Lazy` lock while the first caller runs the synchronous part of the
  factory, and a synchronous throw lands in the task instead of being cached by `Lazy` for good.
- **A failed factory is not cached.** The flight removes itself from `_inFlight` with
  `TryRemove(KeyValuePair)` before publishing the exception; callers already waiting all get it (wrapped,
  see below) and the next call runs the factory again.
- **Factory exceptions: one wrapper per caller.** Each caller gets its own `CacheFactoryException` with
  the factory's exception as `InnerException`, since every waiter awaits the same faulted task and would
  otherwise rethrow one shared instance. `OperationCanceledException` is not wrapped, whether it comes
  from the caller's token or from the cache's (`Dispose`). The cache's own errors (full cache,
  `ObjectDisposedException`) are not factory exceptions and are not wrapped either.
- **A running factory is invisible to the synchronous members.** `TryGetValue`, `TryUpdate`,
  `ContainsKey`, `Count`, `Keys` and `Values` see only `_entries`; they never block. `TryAdd` on a key with
  a running factory returns `false` and leaves the factory alone. `TryRemove` on such a key also detaches
  the flight from `_inFlight` (returning `false`, there is no value yet): callers already waiting still
  get the value, but it is not promoted, and the next `GetOrCreateAsync` starts a new flight.
- **Background expiration: one `PeriodicTimer` sweep.** Every `EvictionInterval` the sweep walks
  `_entries` and removes the expired entries with `TryRemove(KeyValuePair)`, so an entry replaced in the
  meantime is left alone. Reads keep checking expiration on access. `_accessedItemsQueue` is removed.
- **Time comes from a `TimeProvider`.** `MemoryCacheOptions` gets `TimeProvider? TimeProvider = null`
  (`TimeProvider.System` when null), used for the entry timestamps and for the `PeriodicTimer`. The
  timestamps come from its monotonic clock (`GetTimestamp`, durations with `GetElapsedTime`), so wall
  clock changes do not move expiration or eviction order. Tests use
  `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`, added to the test project) and
  `Advance(...)` instead of real `Task.Delay` waits.
- **One `Entry` class** replaces `ICacheItem`, `ValueCacheItem` and `ReferenceCacheItem` (the struct was
  boxed anyway behind the interface). It holds three timestamps:
  - `Created`: when the key entered the cache; never changes. Used by `OldestCreated`.
  - `LastWritten`: when the value was last written; equals `Created` at first, moved by `TryUpdate`.
    Absolute expiration counts from here.
  - `LastAccess`: last read or write, updated atomically (`Interlocked`). Sliding expiration and
    `LeastRecentlyUsed` count from here.

  A read updates `LastAccess` in place, without `TryUpdate` on the dictionary.
- **A flight promotes its value only if it is still the current flight for its key** (reference check
  on `_inFlight`) **and `_entries` has no value for the key**: a detached flight, or a value added
  meanwhile, is never overwritten; the waiters still get the factory's value.
- **Views and expiration**: `ContainsKey` (O(1)), `Keys` and `Values` (O(n), as today) skip expired
  entries. `Count` is `_entries.Count`, O(1) in the number of entries: it includes expired entries the
  sweep has not removed yet, at most one `EvictionInterval` late, and its XML doc says so.
- **Options validation and infinite TTL.** `TimeToLive = Timeout.InfiniteTimeSpan` means no expiration:
  no sweep is started and only the capacity bounds the cache. `null` still means 5 minutes. Any other
  `TimeToLive <= TimeSpan.Zero` throws `ArgumentOutOfRangeException` in the constructor. So does an
  explicit `EvictionInterval` outside the range `PeriodicTimer` accepts (1 ms to about 49.7 days), also
  with an infinite `TimeToLive`. The default, 10% of the time to live, is kept between 300 ms and that
  maximum.
- **`ClearAsync` becomes `Clear()`**: synchronous, it empties `_entries` and detaches every flight in
  `_inFlight`, as `TryRemove` does for one key: waiters still get their value, which is not cached.
- **Clean-ups**: the unused `Result<TValue>` record and the needless `#pragma warning disable CS1998` go;
  every field is assigned before the sweep starts (today `ThrowIfCapacityExceeded` and
  `SlidingExpiration` are set after `DoBackgroundWorkAsync`).
- **Capacity: a hard cap with a throw flag or an eviction policy.**
  - `Capacity = 0` means unlimited (and `ThrowIfCapacityExceeded` is ignored); `Capacity < 0` throws
    `ArgumentOutOfRangeException` in the constructor.
  - Only `_entries` counts; running factories do not. Promoting a factory's value, `TryRemove` and `Clear`
    go through one write lock, so a detached flight is never cached. `TryAdd` takes it only when
    `Capacity > 0`. When the cache is full, the lock also covers the count check, the eviction or throw,
    and the insert. Reads take no lock.
  - With `ThrowIfCapacityExceeded`, a full cache throws `InvalidOperationException`. `TryAdd` throws.
    `GetOrCreateAsync` throws before starting the factory; if the cache fills while the factory runs, the
    value is discarded and every waiter gets the exception.
  - Otherwise `MemoryCacheOptions.EvictionPolicy` picks the victim: `LeastRecentlyUsed` (default, oldest
    `LastAccess`) or `OldestCreated` (oldest `Created`). The victim is found by scanning `_entries`,
    O(n) and only when full. `_addedItemsQueue` is removed.
- Public API: `GetOrCreateAsync`, `TryGetValue`, `TryAdd`, `TryUpdate`, `TryRemove`, `ContainsKey`,
  `Count`, `Keys`, `Values` keep their signatures; `ClearAsync` becomes `Clear()`; `MemoryCacheOptions`
  gains `EvictionPolicy` and `TimeProvider`.

## Bugs to fix

Fixed by the rewrite, each pinned by a test.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | Background expiration (`EvictExpiredAccessedItemsAsync`, `EvictExpiredStaleItemsAsync`, `TryEvictItemIfExpired`) | The accessed-items loop exits as soon as the queue is empty, so it ends at construction. The stale sweep re-enqueues every live key into `_accessedItemsQueue` and then skips the keys in that queue, so after the first sweep no key is checked again: an expired key nobody reads stays in memory for good. `_accessedItemsQueue` grows on every read and every sweep, and is never drained. | An expired entry is removed by the sweep within one `EvictionInterval`, whether or not it was ever read. No structure grows with the number of reads. |
| 2 | Channel pool cleanup (`LoopCleanChannelPoolAsync`) vs `GetOrCreateAsync` | Every `EvictionInterval` the cleanup removes and completes every channel. If it runs between `GetCacheChannel` and `WriteAsync`, the caller gets a `ChannelClosedException`; a new channel can be created for the same key while the old one still runs the factory, so the factory runs twice. | No channels (see *Design change*). Concurrent `GetOrCreateAsync` calls never fail because of the cache's own housekeeping, and the factory runs once per key. |
| 3 | `GetOrCreateAsync` result delivery (`TaskCompletionSource` without `RunContinuationsAsynchronously`, channel with `AllowSynchronousContinuations = true`) | `SetResult` runs the caller's continuation inline on the key's consumer loop, so the next request for that key waits on the previous caller's code; deadlock-prone. | No per-key consumer. The factory starts behind `Task.Yield`, so a slow synchronous factory blocks no other caller's thread. |
| 4 | `GetOrCreateAsync` cancellation | The caller's token only reaches `WriteAsync`, which never waits on an unbounded channel; the factory gets the cache's token and `await self.Task` cannot be cancelled. A cancelled caller waits until the factory ends. | The caller's token cancels the caller's own wait (`WaitAsync(ct)`): that call ends with `OperationCanceledException` at once. The factory, shared by every waiter, gets the cache's token (cancelled by `Dispose`), keeps running and caches its value. A token already cancelled on entry throws before any factory starts. |
| 5 | `Dispose` | Messages still in a channel when the token is cancelled never complete their `TaskCompletionSource`: those callers hang forever. `Dispose` blocks synchronously on every consumer and on the background task, so a factory that ignores the token blocks it. A second `Dispose` throws `ObjectDisposedException` from `Cancel` on the disposed `CancellationTokenSource`. | `Dispose` cancels the cache's token, stops the `PeriodicTimer`, clears the entries and returns at once, without waiting for factories. A waiting caller always completes with the factory's outcome: `OperationCanceledException` if the factory honours the token, otherwise its value, which is no longer cached. `Dispose` is idempotent; afterwards every public member throws `ObjectDisposedException`. |
| 6 | `ThrowIfCapacityExceeded` with the default `Capacity = 0` | `_cache.Count - Capacity == 0` holds on an empty cache, so the first `TryAdd` / `GetOrCreateAsync` throws. | `Capacity = 0` is unlimited; the flag is ignored. |
| 7 | Capacity check (`_cache.Count - Capacity == 0`) | Checked with `==` outside any lock: concurrent adds can push `Count` past `Capacity`, and from then on the check never fires again. | Hard cap: the check and the insert happen under the write lock; `Count` never exceeds `Capacity`. |
| 8 | `TryAdd` with capacity and no throw | Never evicts: `TryAdd` grows the cache past `Capacity`. | `TryAdd` evicts by the policy like `GetOrCreateAsync`. |
| 9 | Eviction (`_addedItemsQueue`, `TryEvictOldestIfNeededAsync`) | The queue is drained only on eviction, so with expirations and no capacity pressure it grows for good. A key removed and re-added has a stale entry ahead in the queue, so eviction removes the newly re-added key instead of the oldest one. Also, `IndexOutOfRangeException` is thrown for a full cache. | No queue: the victim is the entry with the oldest timestamp for the policy. A full cache throws `InvalidOperationException`. |
| 10 | Factory completion (`_cache.TryAdd` result ignored) | If a concurrent `TryAdd` inserted the key while the factory ran, the caller gets the factory's value while the cache keeps the other one, and the key is enqueued twice for eviction. | The factory's value is promoted only if its flight is still current and `_entries` has no value for the key; a value added meanwhile is never overwritten, and the waiters still get the factory's value. |
| 11 | `TryGetValue` | Refreshes the access time with `_cache.TryUpdate(key, new, old)`; when another thread changes the entry in between, `TryUpdate` fails and the read returns `false` for a live key. | A live key is always found; `LastAccess` is updated in place. |
| 12 | `TryUpdate` timestamps (`CacheItem.FromExisting`) | Value types keep the original creation time, so the new value can expire right after the write; reference types reset it. | Same rule for every `TValue`: `TryUpdate` moves `LastWritten` and `LastAccess`, keeps `Created`. |
| 13 | `ContainsKey`, `Keys`, `Values` | Include expired entries until the sweep removes them: `ContainsKey` returns `true` for a key `TryGetValue` reports missing, `Values` returns values the cache treats as stale. | Expired entries are skipped. `Count` alone may include them, documented. |
| 14 | `GetOrCreateAsync` exceptions | Every exception is wrapped in `CacheFactoryException`, `OperationCanceledException` included, so a cancellation is not recognisable as one. | `OperationCanceledException` passes through unwrapped; any other factory exception is wrapped, in a new `CacheFactoryException` per caller. |

## Missing coverage

The new `MemoryCacheTests` follows [docs/architecture/testing.md](../../architecture/testing.md): each
behaviour below is pinned by the caller-visible outcome, with its edge cases and failure paths, one
behaviour per test, `Method_Scenario_Expected` names, FluentAssertions only. All time-based tests use
`FakeTimeProvider`; no test waits on real time.

| Area | Behaviours to cover |
|---|---|
| Background expiration | An expired entry that is never read is gone (`Count`, `ContainsKey`) after the clock advances past its TTL plus one `EvictionInterval`. An entry read before expiring and not read again is removed the same way (bug 1). A live entry survives the sweep. |
| `GetOrCreateAsync`, concurrency | Concurrent calls on many keys while the sweep runs: no exception, the factory runs once per key, every caller gets its key's value (bug 2). |
| `GetOrCreateAsync`, cancellation | A caller cancelling while the factory runs gets `OperationCanceledException` without waiting for the factory; a second caller on the same key still gets the value, and the value is cached. A token cancelled before the call throws and the factory is never invoked (bug 4). |
| `Dispose` | A caller waiting on a factory that honours the token completes with `OperationCanceledException`; on a factory that ignores it, gets the value and the cache stays empty. `Dispose` returns while a factory is still running. A second `Dispose` does not throw. `GetOrCreateAsync`, `TryGetValue`, `TryAdd`, `Count` after `Dispose` throw `ObjectDisposedException` (bug 5). |
| Capacity, unlimited | `Capacity = 0` with `ThrowIfCapacityExceeded = true` accepts any number of entries (bug 6). `Capacity < 0` throws `ArgumentOutOfRangeException`. |
| Capacity, throw | Full cache: `TryAdd` and `GetOrCreateAsync` throw `InvalidOperationException`, and the factory is not invoked. Concurrent adds never leave `Count` above `Capacity` (bug 7). |
| Capacity, `LeastRecentlyUsed` | With `Capacity = 2`, add A and B, read A, add C: B is evicted, A and C stay. Holds for both `TryAdd` and `GetOrCreateAsync` (bug 8). |
| Capacity, `OldestCreated` | Same sequence: A is evicted. Remove A, re-add it, add C: B is evicted, not the re-added A (bug 9). |
| Capacity, running factories | An entry whose factory is still running does not count toward `Capacity` and is never chosen for eviction. |
| `GetOrCreateAsync` vs `TryRemove` + `TryAdd` | Remove the key while its factory runs and `TryAdd` another value: the waiters get the factory's value, the cache holds the added one (bug 10). |
| `GetOrCreateAsync`, failing factory | Every concurrent waiter gets a `CacheFactoryException`, each a distinct instance, all with the same `InnerException`; a factory throwing `OperationCanceledException` gives `OperationCanceledException`, unwrapped (bug 14); the next call runs the factory again; a factory throwing synchronously behaves the same. |
| `TryGetValue`, concurrency | Concurrent reads and `TryUpdate` on a live key: every read returns `true` (bug 11). |
| `TryUpdate`, expiration | For a value type and a reference type alike: after `TryUpdate` at TTL − ε, the key is still live until a full TTL after the update; with `OldestCreated` it keeps its original place (bug 12). `TryUpdate` on a key whose factory is running returns `false`. |
| Views | After the clock passes the TTL and before any sweep: `ContainsKey` is `false`, `Keys` and `Values` leave the key out (bug 13). A key whose factory is running is absent from all four views. `TryRemove` on a running key: waiters get the value, the cache stays empty, the next `GetOrCreateAsync` runs the factory again. |
| `Clear` | Removes every entry (`Count` is 0, `TryGetValue` is `false` for each key). A factory running during `Clear` still completes its waiters, and its value is not cached. |
| Options | `TimeToLive = Timeout.InfiniteTimeSpan`: an entry is still there after the clock advances by years. `TimeToLive` of zero or negative (other than infinite) and an `EvictionInterval` below 1 ms or above about 49.7 days throw `ArgumentOutOfRangeException`. |
| `GetOrCreateAsync`, slow synchronous factory | While the first caller's factory blocks synchronously (e.g. on a `ManualResetEventSlim`), a second call on the same key returns a pending task without blocking its thread (bug 3). |

## Behaviours carried over from the old suite

The old `MemoryCacheTests` (15 tests) is deleted with the code. These behaviours it pinned stay, in the
new class:

- `GetOrCreateAsync` on a missing key creates the value and caches it.
- `GetOrCreateAsync` on a live key returns the cached value without invoking the factory.
- `TryGetValue` on a missing key returns `false` and `default`.
- `TryAdd` on a missing key adds the value; on a present key returns `false` and keeps the old value.
- `TryRemove` on a present key returns its value and the key is gone; on a missing key returns `false`.
- `TryUpdate` on a live key replaces the value; on a missing or expired key returns `false`.
- Absolute expiration: after the TTL, `TryGetValue` is `false` and `GetOrCreateAsync` runs the factory
  again.
- Sliding expiration: each read pushes the expiry forward; without reads the key expires.

The weaknesses found in the old tests become rules for the new class:

- **No real time** (`Task.Delay` with 150–500 ms margins): `FakeTimeProvider.Advance`.
- **Recreation is proven by counting factory calls** and returning a different value on the second
  call, not by `TryGetValue` alone (the old `…_TimeToLiveExceeded_RecreatesItem` passed without any
  recreation).
- **Concurrency tests force the overlap**: the factory waits on a `TaskCompletionSource` until every
  call has started, then the test asserts one factory call and that every caller got the value (the old
  `…_ConcurrentCalls_InvokesFactoryOnce` used a synchronous factory, so calls might never overlap).
- **One behaviour per test**: present and missing key are separate tests (the old `ContainsKey_…` and
  `TryUpdate_…` bundled both).
- **Capacity tests state the `EvictionPolicy`** instead of relying on the default.

## Decisions

- **Rewrite instead of fix** (see *Design change*).
- **`Hector.Threading.AsyncLazy<T>` instead of a raw `Lazy<Task<T>>`**: same guarantees
  (`LazyThreadSafetyMode.ExecutionAndPublication`), and it lives in `Hector.Threading` itself
  (`src/Hector.Threading/AsyncLazy.cs`, moved from `Hector` in #57).
- **Full sweep instead of an expiration-ordered structure**: O(n) every `EvictionInterval` (10% of the
  TTL by default), but simple and correct with sliding expiration, where the expiry moves on every read.
- **Injected `TimeProvider`**: makes expiration testable without real waits; optional, so the default
  behaviour is unchanged.
- **The caller's token cancels the wait, not the factory**: the factory is shared by every waiter on the
  key, so one caller must not fail the others. `HybridCache` goes further and cancels the factory when
  the last waiter leaves (a caller refcount per flight); rejected here: the factory always runs to the end
  and its value is cached, so a call that is abandoned still warms the cache.
- **`Dispose` does not wait for factories**, so no `IAsyncDisposable`: waiting would bring back the
  blocking `Dispose` of bug 5.
- **Capacity is kept**, with a configurable policy: both policies share the scan, only the timestamp
  differs. LRU is the default because it is what a cache is expected to do.
- **Victim found by an O(n) scan** instead of an LRU list: the list would need a lock on every read; the
  scan costs only when the cache is full.
- **`InvalidOperationException` for a full cache**: `IndexOutOfRangeException` is reserved by the runtime
  for array indexes. Breaking for callers catching it; none in the repo.
- **Absolute expiration counts from `LastWritten`, not `Created`**: the TTL measures how fresh the value
  is, so a rewritten value gets a full TTL; `Created` stays the true creation time, for `OldestCreated`.
- **`CacheFactoryException` is kept, one per caller**: it isolates each caller from the shared
  exception instance; cancellation stays unwrapped so callers can catch it as such. Not wrapping at all
  (as `HybridCache` does) was rejected for the shared-instance reason.
- **`Timeout.InfiniteTimeSpan` for "never expires"**: the .NET convention; covers a memoization cache
  bounded only by capacity. `null` keeps its 5-minute meaning so existing callers do not change.
- **`Clear()` replaces `ClearAsync()`**: nothing is left to await, and an `Async` method with no
  asynchronous work misleads the caller. Breaking; no caller in the repo.
- **Separate dictionary for in-flight operations**: running factories never mix with values, so
  `Count` is the plain dictionary count and no member has to filter pending entries.
- **Views skip expired entries, `Count` does not**: an expired entry is absent for the rest of the API,
  so `ContainsKey`, `Keys` and `Values` agree with `TryGetValue`; `Count` stays cheap and its lag is
  bounded by `EvictionInterval`.

## Acceptance criteria

- `CacheChannel.cs` and `CacheItem.cs` are gone; `MemoryCache.cs` and `MemoryCacheTests.cs` are written
  again from this spec.
- Bugs 1 to 14 are fixed, each pinned by a test.
- Every behaviour in *Missing coverage* and in *Behaviours carried over from the old suite* has a test,
  and the new class follows the rules above and `docs/architecture/testing.md`.
- `Microsoft.Extensions.TimeProvider.Testing` is referenced by `Hector.Threading.Tests` (version in
  `src/Directory.Packages.props`).
- `dotnet test src/Hector.Threading.Tests` is green.
