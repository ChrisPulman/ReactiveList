# AGENTS.md

Instructions for AI coding agents working in `ReactiveList`.

## 1. Repository Orientation

`ReactiveList` provides thread-safe, observable collections, sharded quaternary collections with secondary indexes, and reactive filtered, sorted, grouped, and dynamic views for .NET.

### Project Layout

All MSBuild, solution, build, and test files live under `./src`:

- `src/ReactiveList.slnx`: XML solution file containing libraries, tests, examples, and benchmarks.
- `src/ReactiveList/`: Core library (`ReactiveList.*` namespaces) built on `ReactiveUI.Primitives` with zero `System.Reactive` dependency.
- `src/ReactiveList.Reactive/`: Companion library (`ReactiveList.Reactive.*` namespaces) compiling the same linked source files with `REACTIVELIST_REACTIVE` defined over `System.Reactive` and `ReactiveUI.Primitives.Reactive`.
- `src/tests/ReactiveList.Tests/`: TUnit suite compiled against `ReactiveList`.
- `src/tests/ReactiveList.Reactive.Tests/`: TUnit suite compiling the shared test files with `REACTIVELIST_REACTIVE` against `ReactiveList.Reactive`.
- `src/tests/ReactiveListTestApp.Tests/`: Tests for the sample application.
- `src/benchmarks/ReactiveList.Benchmarks/`: BenchmarkDotNet suite for hot-path, allocation, concurrency, and A/B verification.
- `src/examples/ReactiveListTestApp/`: Sample console application exercising collections and views.

Because `ReactiveList.Reactive` and `ReactiveList.Reactive.Tests` link the `.cs` files from `ReactiveList` and `ReactiveList.Tests`, every source or test edit must compile cleanly in both modes (`#if REACTIVELIST_REACTIVE` and default).

### Target Frameworks and Tooling

- **Shipping libraries (`ReactiveList`, `ReactiveList.Reactive`):** `net10.0;net11.0;net47;net471;net472;net48;net481` (`EnableWindowsTargeting=true` builds `.NET Framework` targets on Linux and macOS).
- **Tests, examples, and benchmarks:** Multi-target `net10.0;net11.0`.
- **Single-file C# helper tools (`dotnet run app.cs`):** Target `net11.0`.
- **Scripting restrictions:** Write all automation, trace readers, and benchmark comparison scripts as C# apps run via `dotnet run`. Python, Node.js, `sed`, `awk`, `perl`, and shell output redirection (`>`, `>>`, `2>&1`, `2>/dev/null`) are prohibited.

### Build, Test, and Public API Commands

Run `dotnet` commands from `./src`:

```bash
dotnet restore ReactiveList.slnx
dotnet build ReactiveList.slnx --no-restore -c Release -warnaserror
dotnet test --project tests/ReactiveList.Tests/ReactiveList.Tests.csproj -c Release
dotnet test --project tests/ReactiveList.Reactive.Tests/ReactiveList.Reactive.Tests.csproj -c Release
dotnet test --project tests/ReactiveListTestApp.Tests/ReactiveListTestApp.Tests.csproj -c Release
```

To filter to a single test on Microsoft.Testing.Platform (MTP) + TUnit, pass runner flags after `--` and never pass `--no-build`:

```bash
dotnet test --project tests/ReactiveList.Tests/ReactiveList.Tests.csproj -c Release -- --treenode-filter "/*/*/ReactiveViewTests/*"
```

### Analyzer, Public API, and Verification Gates

- **Never weaken `.editorconfig`:** Never add `NoWarn`, `#pragma warning disable`, `[SuppressMessage]`, `GlobalSuppressions`, or `.editorconfig` severity overrides that lower or disable any rule (`StyleSharp`, `PerformanceSharp`, `SecuritySharp`, `PublicApiSharp.Analyzers`, `Microsoft.CodeAnalysis.NetAnalyzers`). Fix every diagnostic in code.
- **Public API tracking:** Any intentional public API addition or change must update the per-TFM `PublicAPI/<tfm>/PublicAPI.txt` baselines in both `src/ReactiveList/PublicAPI/` and `src/ReactiveList.Reactive/PublicAPI/`.
- **MSBuild `<Using>` items:** Declare common project-wide namespaces and TFM/mode aliases as `<Using>` items in each `.csproj` (or `src/Directory.Build.props`) instead of `GlobalUsings.cs` files or repetitive `#if REACTIVELIST_REACTIVE` `using` headers.
- **Deterministic async tests:** Never use blind `await Task.Delay(...)` sleeps to wait for buffered views or background notification channels. Use `TestWaitHelpers.WaitUntilAsync` or `TestWaitHelpers.WaitForPropertyChangedAsync` bounded by a maximum timeout.

---

## 2. Thread Safety and Concurrency Rules

Thread safety is a core contract of `ReactiveList`. Every collection, secondary index, stream pipeline, and reactive view must remain safe under concurrent multi-threaded reads, writes, subscriptions, and disposal. Never trade correctness, memory-model visibility, or disposal safety for a micro-benchmark win.

| Area | Mandatory Rule |
| :--- | :--- |
| **Lock primitive** | Use the repo `Lock` alias (`System.Threading.Lock` on `net10.0+`, `object` on `.NET Framework`) for short, non-recursive mutual exclusion. Never `lock (this)` or lock on public instances or `Type` objects. |
| **Sharded lock order** | In `QuaternaryList<T>` and `QuaternaryDictionary<TKey, TValue>`, operations that acquire multiple shard locks must take them in ascending order and release them in reverse order inside `finally`. Never acquire a lower-numbered shard lock while holding a higher-numbered one. |
| **Idempotent disposal** | Guard `Dispose` and `Dispose(bool)` with an atomic latch: `if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }` (`PSH1306`). Check `Volatile.Read(ref _disposed) != 0` on entry to operations that throw `ObjectDisposedException`. |
| **Memory-model visibility** | Every non-`Interlocked` read of a field mutated via `Interlocked.*` (`_disposed`, `_version`, counters, state references) must use `Volatile.Read` (`PSH1307`). Never publish multi-field state via plain writes; swap a single immutable state object or snapshot reference with `Interlocked.CompareExchange` or `Volatile.Write`. |
| **Callback reentrancy** | Never invoke external user delegates (filter predicates when avoidable, `IObserver<T>.OnNext`, `CollectionChanged`, `PropertyChanged`) while holding internal shard or mutation locks if reentrant callbacks can deadlock or observe half-updated invariants. Capture notification state inside the lock, release the lock, and dispatch outside or via the single-reader notification channel. |
| **Async & cancellation** | Construct `TaskCompletionSource<T>` with `TaskCreationOptions.RunContinuationsAsynchronously`. Use `CancellationToken.UnsafeRegister` when `ExecutionContext` capture is unneeded (`PSH1309`). Use `ConfigureAwait(false)` on internal awaits. Pass `CancellationToken` explicitly where async work is cancellable, and never block synchronously on tasks (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`, `Thread.Sleep`). |

---

## 3. Fast-Path Architecture

Optimize by skipping unnecessary work first, then keeping the uncontended steady-state path small enough for the JIT to inline.

### 1. Ordered Early Exits at Method Entry

Structure public and internal mutation/query methods so cheap checks reject no-op work before any lock acquisition, heap allocation, pool rental, or channel write:

1. **Disposal and guard checks:** Validate arguments (`ThrowHelper`) and disposal (`ThrowIfDisposed`) using compact helper calls.
2. **Empty or no-op short-circuits:** Return immediately when `items` is empty (`count == 0`, `span.IsEmpty`), when `Clear()` is called on an already empty collection, or when an update does not change state.
3. **Zero-observer short-circuits:** Check `HasChangeObservers()` (`_streamPipeline?.HasObservers == true` or non-null `CollectionChanged`) *before* constructing `ChangeSet<T>`, renting `PooledBatch<T>` buffers, or writing to `_eventChannel`. Most mutations in data-loading phases occur before UI views subscribe; observerless mutations must pay near-zero notification cost.

### 2. Cold-Gate Splitting for JIT Inlining

The .NET 10 and later JIT can inline some methods that contain `try`/`finally`. The presence of a lock is not enough to decide whether to split a method. Use measurements to justify a split on modern targets. Keep large branches and uncommon work out of the steady-state path:

- Keep hot steady-state paths (`Count`, indexer reads, `AsSpan`, observerless fast checks, lazy-initialized pipeline/channel reads) small and mark tiny wrappers `[MethodImpl(MethodImplOptions.AggressiveInlining)]`.
- Read lazy-initialized references (`_streamPipeline`, `_eventChannel`) via `Volatile.Read` on the warm path, and split lock-protected initialization (`EnsureEventProcessorStarted`, `CreateStreamObservable`), buffer resizing, contention fallback, and exception throwing into `[MethodImpl(MethodImplOptions.NoInlining)]` slow-path methods.

### 3. Single-Item vs Batch and Zero-Throttle Paths

- Never allocate or rent a batch array for single-item `Add`, `Insert`, `Remove`, `Move`, or `Update` notifications; carry the single item directly in the `CacheNotify<T>` or single-element `ChangeSet<T>` struct.
- Reserve `PooledBatch<T>` (`ArrayPool<T>.Shared`) strictly for multi-item range and batch operations.
- When `throttle <= TimeSpan.Zero` and `Sequencer.Immediate` is specified on synchronous views, dispatch directly without scheduling timer callbacks or intermediate time-window buffers.

---

## 4. Allocation, Data-Layout, and Idiomatic C# Rules

Use sealed classes and composition instead of custom base classes. Interfaces are allowed. Inherit from a class or leave it unsealed only when an external dependency requires it.

Library hot paths must minimize GC pressure, pointer chasing, and interface dispatch across all supported target frameworks.

- **Zero LINQ, zero `Regex`, and zero `yield return` on production hot paths:** `System.Linq`, `System.Text.RegularExpressions`, and iterator state machines (`yield return`) are banned on hot paths in `src/ReactiveList` and `src/ReactiveList.Reactive` (LINQ is permitted in test projects for assertion clarity). Use indexed `for` loops over `T[]`, `Span<T>`, `ReadOnlySpan<T>`, and `List<T>`.
- **Frozen collections are banned:** Do not use `System.Collections.Frozen`, `FrozenDictionary`, `FrozenSet`, `ToFrozenDictionary`, or `ToFrozenSet`. `ReactiveList` is a reusable library and cannot assume a long-running host process to amortize construction cost. Use `Dictionary<TKey, TValue>` and `HashSet<T>` with explicit capacity hints where size is known, and always pass `StringComparer.Ordinal` for string keys (index names, property names).
- **Concrete collection types (`CA1859`):** Type fields, locals, parameters, and internal return values as concrete `List<T>`, `Dictionary<TKey, TValue>`, `HashSet<T>`, or `T[]` rather than `IList<T>`, `ICollection<T>`, `IDictionary<TKey, TValue>`, or `IEnumerable<T>` so `foreach` uses non-allocating struct enumerators and method calls devirtualize.
- **Single-lookup dictionary operations:** Never pair `ContainsKey` with an indexer read/write. Use `TryGetValue`, `Remove(key, out value)`, and `DictionaryCompat` for ref-based updates. Keep runtime choices such as `CollectionsMarshal` and their .NET Framework fallbacks in shared internal static helpers, not at the call sites.
- **Zero closure allocations (`IDE0320`):** Mark all production lambdas and local functions `static`. Pass context explicitly through state parameters (`Scope.Create(state, static s => ...)`) using named positional `record` or `readonly record struct` types rather than value tuples across method boundaries.
- **Cached event args and singletons:** Reuse `static readonly` `PropertyChangedEventArgs` (`Count`, `Item[]`), `NotifyCollectionChangedEventArgs` (`Reset`), empty `ChangeSet<T>.Empty`, `Array.Empty<T>()` / `[]`, and stateless `IComparer<T>` instances instead of allocating per notification.
- **Safe `ArrayPool<T>` discipline:** Always return rented `ArrayPool<T>.Shared` buffers inside `finally` (or via deterministic `PooledBatch<T>.Dispose()`). Pass `clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>()` (or `Array.Clear(buffer, 0, count)`) when returning buffers so pooled arrays never retain references to user objects. Never use `stackalloc` inside a loop.
- **Compact value-type carriers:** Keep per-notification carriers (`CacheNotify<T>`, `Change<T>`, `ChangeSet<T>`) as `readonly` structs. Pass structs larger than pointer size by `in` where supported (`NET8_0_OR_GREATER`).
- **Trim and Native AOT compatibility:** Keep `net10.0` and `net11.0` completely reflection-free so `IsTrimmable` and `IsAotCompatible` pass with zero warnings (`IL2xxx` / `IL3xxx`). When expressions are inspected (such as `AutoRefresh` property selectors), walk the `MemberExpression` tree directly without `Expression.Compile()`.

---

## 5. Heavy Benchmarking and Detached-HEAD Worktree A/B Workflow

Never claim a performance or allocation improvement from code inspection or single-shot wall-clock runs. Every non-trivial change to collections, shards, secondary indexes, or reactive views must be measured with BenchmarkDotNet in `src/benchmarks/ReactiveList.Benchmarks` on **both `net10.0` and `net11.0`** in `Release` configuration.

### Required Benchmark Coverage Matrix

Benchmark suites covering a changed path must include `[MemoryDiagnoser]` and span three regimes:

1. **Fixed-cost floor (`0` or `1` item, `0` observers):** Exposes per-call setup, guard, lock, and allocation overhead that bulk loops hide.
2. **Interactive view workload (`16` to `128` items, active view/observer):** Measures realistic UI-bound notification, filtering, sorting, grouping, and throttling costs.
3. **Bulk and contended throughput (`1,000` to `10,000+` items, multi-threaded shard access):** Measures cache locality, shard contention, `ArrayPool<T>` churn, and secondary-index lookup scaling.

### Detached-HEAD `git worktree` A/B Procedure

Compare candidate changes against the baseline commit on the same machine, in the same session, using an isolated detached-HEAD worktree outside the repository so thermal drift and background load affect both trees equally:

1. **Create a detached-HEAD baseline worktree in `~/.cache`:**
   ```bash
   mkdir -p ~/.cache/reactivelist/benchmark-comparisons/run-01
   git worktree add --detach ~/.cache/reactivelist/benchmark-comparisons/run-01/baseline HEAD
   ```
   (Replace `HEAD` with `main` or the exact baseline commit SHA if changes are already committed on a branch.)
2. **Sync benchmark definitions into the baseline worktree:** Copy `src/benchmarks/ReactiveList.Benchmarks/` from the candidate workspace into `~/.cache/reactivelist/benchmark-comparisons/run-01/baseline/src/benchmarks/ReactiveList.Benchmarks/` so both baseline and candidate run the exact same `[Benchmark]` methods, `[Params]`, and diagnosers against their respective library implementations.
3. **Pre-build both trees in `Release` before timing:** Build `ReactiveList.Benchmarks.csproj` (`-c Release`) in both the detached baseline worktree and the candidate workspace for `net10.0` and `net11.0` so compilation heat never pollutes the first timed pass.
4. **Run interleaved A-B-B-A passes:** Execute four passes in order (`baseline-1`, `candidate-1`, `candidate-2`, `baseline-2`), batching all relevant `--filter` patterns into a single BenchmarkDotNet invocation per pass and writing `--artifacts` to `~/.cache/reactivelist/benchmark-comparisons/run-01/<pass-name>`:
   - On Linux, pin benchmark processes to dedicated physical cores (avoiding SMT sibling threads on the same physical core) with `taskset -c <cores>` and elevate scheduling priority when permitted.
   - Keep GC configuration (`Server` vs `Workstation` and DATAS settings) identical between baseline and candidate.
5. **Evaluate keep-or-revert gates:**
   - **Throughput:** A movement is real only if `candidate-1` vs `baseline-1` and `candidate-2` vs `baseline-2` agree in direction and clear BenchmarkDotNet's `Mean +/- Error` intervals. Overlapping error bars are **inconclusive**; revert extra code complexity when timings are inconclusive.
   - **Allocations:** `Allocated` bytes per operation on steady-state hot paths must be `<=` baseline (and `0 B` on observerless/read/lookup fast paths).
   - **Framework parity:** Verify both `net10.0` and `net11.0`; investigate any runtime-specific divergence before accepting the change.
6. **Clean up the detached worktree:** Always remove the temporary worktree when finished:
   ```bash
   git worktree remove --force ~/.cache/reactivelist/benchmark-comparisons/run-01/baseline
   ```

Automate multi-pass A-B-B-A orchestration and JSON report comparison with a single-file C# app (`dotnet run ~/.cache/reactivelist/CompareBenchmarks.cs`), never shell loops or Python.

---

## 6. Profiling with `EventPipe`, `dotTrace`, and `dotMemory`

When diagnosing regressions, hunting hidden allocations, or verifying view/subscription lifetimes, combine BenchmarkDotNet with runtime traces and JetBrains CLI profilers.

### Strict Separation of Profiling and Timing

**Never use a profiled run as timing evidence.** `EventPipe`, `dotTrace`, and `dotMemory` add sampling, stack-walk, or allocation-hook overhead and can alter JIT inlining and thread scheduling. Use profilers strictly to identify *where* CPU cycles, allocations, contention, or retained objects originate; then detach all profilers and run the clean BenchmarkDotNet A/B comparison to measure the actual wall-clock effect.

### CLI Tool Setup (User-Wide Only)

Install profiling tools at the user level only; never add profiler packages to `Directory.Packages.props` or any `.csproj`:

- **`dotTrace` CLI:** Install once as a global .NET tool:
  ```bash
  dotnet tool install --global JetBrains.dotTrace.GlobalTools --allow-roll-forward
  ```
- **`dotMemory` CLI:** Download the standalone `JetBrains.dotMemory.Console.<rid>` NuGet archive (`linux-x64`, `osx-arm64`, `win-x64`) and extract its `tools/` directory onto a user folder on `PATH` (`dotMemory` is a standalone launcher, not a `dotnet tool`).

### 1. CPU and Contention Profiling (`dotTrace` and `EventPipe CpuSampling`)

Use CPU sampling to locate hot methods, shard lock contention, comparator/predicate overhead, and channel-dispatch bottlenecks:

- **Capture with `dotTrace`:** Run against a Release benchmark or focused workload driver on `net11.0`, saving snapshots outside the repository:
  ```bash
  dottrace start --framework net11.0 --save-to ~/.cache/reactivelist/profiles/candidate.dtp -- dotnet exec src/benchmarks/ReactiveList.Benchmarks/bin/Release/net11.0/ReactiveList.Benchmarks.dll --filter "*Quaternary*" --job Short
  ```
  Use `dottrace attach <pid>` when inspecting a live long-running workload.
- **Paired detached-HEAD baseline profiling:** When diagnosing why a benchmark moved or hunting a regression, capture `.dtp` or `.nettrace` (`[EventPipeProfiler(EventPipeProfile.CpuSampling)]`) snapshots from **both** the detached-HEAD baseline worktree binary and the candidate binary under identical parameters, then compare inclusive and self call-tree shares across `ReactiveList` frames.
- **Safepoint awareness:** Sampling profilers bias line-level hits toward GC safepoints, loop back-edges, and lock/atomic instructions. Treat method-level inclusive/self deltas and call counts as primary signals, and validate every hypothesis with a profiler-off A/B benchmark.

### 2. Transient Allocation Auditing (`EventPipe GcVerbose`)

`[MemoryDiagnoser]` reports total bytes per operation, not *which type* or *which line* allocated them. When `Allocated > 0 B` appears unexpectedly or increases vs baseline:

1. **Collect `GCAllocationTick` stacks:** Run a focused workload under `EventPipeProfile.GcVerbose` (or set `DOTNET_EnableEventPipe=1`, `DOTNET_EventPipeOutputPath=~/.cache/reactivelist/profiles/alloc.nettrace`, `DOTNET_EventPipeConfig=Microsoft-Windows-DotNETRuntime:0x1:5` around an iteration loop bracketed by `EventSource` markers).
2. **Clear the sampling quantum:** `GCAllocationTick` samples roughly once per 100 KB of allocations. Repeat the workload enough iterations in a single process to record at least 15 ticks per allocation site so sampling jitter is never mistaken for a fix or regression. Include a `0`-item / `1`-item control case to separate one-time setup cost from per-item steady-state cost.
3. **Attribute ticks in C#:** Parse the `.nettrace` file with a throwaway single-file C# app using `Microsoft.Diagnostics.Tracing.TraceEvent` in `~/.cache/reactivelist/`, grouping ticks by `(AllocatedType, nearest ReactiveList method and source line)` and diffing candidate against the detached-HEAD baseline worktree trace.
4. **Zero steady-state allocation standard:** Core collection reads, observerless mutations, secondary-index lookups, and pooled batch paths must allocate zero steady-state managed bytes (aside from amortized backing-capacity growth). Any unavoidable allocation on an observed/view path must be justified with concrete trace output naming the allocated type, call chain, and why struct state, `static` lambdas, or `ArrayPool<T>` was rejected.

### 3. Heap Retention and Subscription Lifetime Auditing (`dotMemory`)

Reactive collections and views are a prime source of subtle memory leaks if subscriptions, secondary indexes, or pooled arrays retain references. Use `dotMemory` whenever modifying `Dispose`, `_streamPipeline`, `AutoRefresh`, secondary indexes, `PooledBatch<T>`, or `Views`:

- **Capture heap snapshots:** Drive a Release harness through warm-up -> subscribe/create views -> mutate/rebuild -> `Clear()` / `Dispose()` -> forced `GC.Collect()`/`GC.WaitForPendingFinalizers()`/`GC.Collect()`, capturing snapshots with `dotmemory start --save-to-dir ~/.cache/reactivelist/profiles` or `dotmemory get-snapshot <pid>` (comparing against a detached-HEAD baseline worktree snapshot when investigating memory growth).
- **Verify all four retention invariants:**
  1. **Zero leaked views or observers:** Disposed views (`ReactiveView<T>`, `FilteredReactiveView<T>`, `SortedReactiveView<T>`, `GroupedReactiveView<T, TKey>`, `Dynamic*View`, `SecondaryIndex*View`) have zero live instances retained by source collections, schedulers, or event handlers.
  2. **Zero stale item retention:** Removed or cleared elements and secondary-index keys are absent from shard storage, `_secondaryIndices`, and returned `ArrayPool<T>.Shared` arrays.
  3. **Clean `AutoRefresh` detachment:** Per-item `PropertyChanged` handlers detach immediately when items are removed, replaced, or cleared, or when the `AutoRefresh` subscription is disposed.
  4. **Drained notification channels:** `_eventChannel` queues return to zero buffered items at idle and complete cleanly on collection disposal.

### Evidence and Scratch Hygiene

Keep all `.nettrace` traces, `.dtp` and `.dmw` profiler workspaces, detached baseline worktrees, raw BenchmarkDotNet artifacts, and one-off C# analysis programs under `~/.cache/reactivelist/` (and delete any short-lived `/tmp` files before finishing). Never commit raw profile captures, benchmark dumps, or throwaway scripts into the repository; summarize concrete numbers and findings in commit or PR descriptions.
