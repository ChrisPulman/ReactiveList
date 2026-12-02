<div align="center">

<a href="https://github.com/reactiveui/ReactiveList"><img src="images/logo_256.png" alt="ReactiveList" width="128"></a>

# ReactiveList

**Fast, thread-safe observable collections and live views for .NET.**

[![Build](https://img.shields.io/github/actions/workflow/status/reactiveui/ReactiveList/ci-build.yml?branch=main&label=build&logo=githubactions&logoColor=white)](https://github.com/reactiveui/ReactiveList/actions/workflows/ci-build.yml)
[![NuGet](https://img.shields.io/nuget/v/ReactiveList?label=nuget&logo=nuget&logoColor=white&color=004880)](https://www.nuget.org/packages/ReactiveList)
[![Downloads](https://img.shields.io/nuget/dt/ReactiveList?label=downloads&logo=nuget&logoColor=white&color=004880)](https://www.nuget.org/packages/ReactiveList)
[![Coverage](https://img.shields.io/codecov/c/github/reactiveui/ReactiveList?label=coverage&logo=codecov&logoColor=white)](https://codecov.io/gh/reactiveui/ReactiveList)
[![License](https://img.shields.io/github/license/reactiveui/ReactiveList?color=blue)](https://github.com/reactiveui/ReactiveList/blob/main/LICENSE)
[![Discussions](https://img.shields.io/badge/discussions-ask%20a%20question-8A2BE2?logo=github&logoColor=white)](https://github.com/reactiveui/ReactiveList/discussions)

</div>

ReactiveList gives you lists, dictionaries, and live views that push updates as their items change. An observable collection is a collection you can subscribe to. When code adds, edits, moves, or removes items, the collection sends each change to your subscribers and UI bindings.

Every collection is thread-safe and avoids reflection at run time, so it works with trimming and Native AOT on modern .NET.

Supported targets: `net10.0`, `net11.0`, `net47`, `net471`, `net472`, `net48`, and `net481`.

## Contents

- [Install](#install)
- [Package selection](#package-selection)
- [Migrating to v7.0](#migrating-to-v70)
- [Quick start](#quick-start)
- [Using R3](#using-r3)
- [Core concepts](#core-concepts)
- [Collections](#collections)
- [Views](#views)
- [Live queries](#live-queries)
- [Extension methods](#extension-methods)
- [API overview](#api-overview)
- [Thread safety](#thread-safety)
- [Performance](#performance)
- [Building and testing](#building-and-testing)
- [Core team](#core-team)
- [Contribute](#contribute)
- [Sponsors](#sponsors)

## Install

Install the lean package when you do not need `System.Reactive`:

```bash
dotnet add package ReactiveList
```

Install the `System.Reactive` package when your app already uses Rx schedulers and operators:

```bash
dotnet add package ReactiveList.Reactive
```

NuGet brings in the matching runtime dependency for you:

- `ReactiveList` references `ReactiveUI.Primitives`.
- `ReactiveList.Reactive` references `ReactiveUI.Primitives.Reactive` and `System.Reactive`.

## Package selection

Reference one package in a project, not both. Each package uses its own root namespace and scheduling type.

A sequencer (`ISequencer`) decides when and on which thread work runs in `ReactiveUI.Primitives`. In `System.Reactive`, an `IScheduler` does the same job.

| Package | Dependency | Root namespace | Scheduler type | Use when |
| --- | --- | --- | --- | --- |
| `ReactiveList` | `ReactiveUI.Primitives` | `ReactiveList.*` | `ReactiveUI.Primitives.Concurrency.ISequencer` | You want standard .NET `IObservable<T>` with no `System.Reactive` dependency, or you use R3. |
| `ReactiveList.Reactive` | `ReactiveUI.Primitives.Reactive` and `System.Reactive` | `ReactiveList.Reactive.*` | `System.Reactive.Concurrency.IScheduler` | Your app already uses `System.Reactive` operators and `IScheduler`. |

### Lean package imports

```csharp
using ReactiveList;
using ReactiveList.Collections;
using ReactiveList.Core;
using ReactiveList.Queries;
using ReactiveList.Views;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
```

### System.Reactive package imports

```csharp
using System.Reactive.Concurrency;
using ReactiveList.Reactive;
using ReactiveList.Reactive.Collections;
using ReactiveList.Reactive.Core;
using ReactiveList.Reactive.Queries;
using ReactiveList.Reactive.Views;
using ReactiveUI.Primitives.Reactive;
```

### What each namespace holds

The `ReactiveList.Reactive` package uses the same layout under `ReactiveList.Reactive`.

| Namespace | Contents |
| --- | --- |
| `ReactiveList` | The `ReactiveListExtensions` and `QuaternaryExtensions` operators, such as `CreateView`, `SortBy`, `GroupBy` and `Connect`. |
| `ReactiveList.Collections` | The collections and their interfaces: `ReactiveList<T>`, `Reactive2DList<T>`, `QuaternaryList<T>`, `QuaternaryDictionary<TKey, TValue>`, `IReactiveSource<T>`, `IVersionedSnapshotSource<T>`, `ReactiveSourceOptions` and `NotificationDeferral`. |
| `ReactiveList.Core` | Notification types and helpers: `CacheNotify<T>`, `CacheAction`, `Change<T>`, `ChangeSet<T>`, `PooledBatch<T>`, `ReactiveGroup<TKey, T>`, `SecondaryIndex<T, TKey>` and `CacheNotifyExtensions`. |
| `ReactiveList.Views` | The view types, such as `FilteredReactiveView<T>`, `SortedReactiveView<T>` and `GroupedReactiveView<T, TKey>`. |
| `ReactiveList.Queries` | Live queries: the `Live` property, `LiveQuery<T>`, `LiveView<T>` and `LiveGroupView<TKey, T>`. |

## Migrating to v7.0

Version 7.0 adopts ReactiveUI namespace standards and targets `.NET 10`, `.NET 11`, and `.NET Framework 4.7` to `4.8.1`. The NuGet package names stay `ReactiveList` and `ReactiveList.Reactive`.

1. Update your `using` directives to the new root namespaces:

| Package | v5 / v6 namespace | v7 namespace |
| --- | --- | --- |
| `ReactiveList` | `CP.Primitives` | `ReactiveList` |
| `ReactiveList` | `CP.Primitives.Collections` | `ReactiveList.Collections` |
| `ReactiveList` | `CP.Primitives.Core` | `ReactiveList.Core` |
| `ReactiveList` | `CP.Primitives.Views` | `ReactiveList.Views` |
| `ReactiveList.Reactive` | `CP.Reactive` | `ReactiveList.Reactive` |
| `ReactiveList.Reactive` | `CP.Reactive.Collections` | `ReactiveList.Reactive.Collections` |
| `ReactiveList.Reactive` | `CP.Reactive.Core` | `ReactiveList.Reactive.Core` |
| `ReactiveList.Reactive` | `CP.Reactive.Views` | `ReactiveList.Reactive.Views` |

2. Rebuild your project before changing any logic. Almost every upgrade error is a namespace import.
3. Keep `ReactiveList` and `ReactiveList.Reactive` in separate assemblies when possible. Referencing both in one file puts two `Subscribe` extension methods in scope.

Version 7.0 also changes some types and behaviour:

- **Sealed classes:** every library class is sealed, so you can no longer derive from a collection or view. Wrap one in your own type instead.
- **No shared base class:** the abstract base class of the quaternary collections is gone. Code that used it should use `QuaternaryList<T>`, `QuaternaryDictionary<TKey, TValue>` or their interfaces.
- **`Reactive2DList<T>`:** it no longer derives from `ReactiveList<ReactiveList<T>>`. It implements `IReactiveList<ReactiveList<T>>`, so pass it through that interface.
- **Filtered view order:** a filtered view always lists items in source order. An item that starts to match after an update goes to its source position, not to the end.
- **Parameter names:** some parameter names changed to match their interfaces. This affects only calls that use named arguments.

New in 7.0: [live queries](#live-queries), [deferred notifications](#deferring-notifications), [versioned snapshots](#versioned-snapshots) and the view [`BatchResetLimit`](#batch-reset-limit).

## Quick start

### Lean package

```csharp
using ReactiveList.Collections;
using ReactiveList.Core;
using ReactiveUI.Primitives;

using var orders = new ReactiveList<Order>();

using var subscription = orders.Stream.Subscribe(notification =>
{
    if (notification.Action == CacheAction.Added && notification.Item is not null)
    {
        Console.WriteLine($"Added order {notification.Item.Id}");
    }
});

orders.Add(new Order(1, 125.00m));
orders.AddRange([new Order(2, 40.00m), new Order(3, 75.00m)]);

public sealed record Order(int Id, decimal Amount);
```

### System.Reactive package

```csharp
using System.Reactive.Concurrency;
using ReactiveList.Reactive;
using ReactiveList.Reactive.Collections;
using ReactiveList.Reactive.Core;

using var orders = new ReactiveList<Order>();

using var subscription = orders.Stream.Subscribe(notification =>
{
    if (notification.Action == CacheAction.Added && notification.Item is not null)
    {
        Console.WriteLine($"Added order {notification.Item.Id}");
    }
});

orders.Add(new Order(1, 125.00m));
using var view = orders.CreateView(ImmediateScheduler.Instance, throttleMs: 0);

public sealed record Order(int Id, decimal Amount);
```

### Batch edits

`Edit` groups multiple list changes into one transaction and sends a single batch notification when your callback finishes.

```csharp
using ReactiveList.Collections;

using var list = new ReactiveList<string>();

list.Edit(editor =>
{
    editor.Add("alpha");
    editor.Add("beta");
    editor.Insert(1, "middle");
    _ = editor.Remove("alpha");
});
```

## Using R3

ReactiveList does not require R3. When your project references both `ReactiveList` and `R3`, add the `ReactiveUI.Primitives` R3 bridge generator to convert streams at your application boundary:

```bash
dotnet add package ReactiveList
dotnet add package R3
dotnet add package ReactiveUI.Primitives.R3Bridge.Generator
```

Import `ReactiveUI.Primitives.R3Bridge` to convert between `IObservable<T>` and `R3.Observable<T>`:

```csharp
using ReactiveList;
using ReactiveList.Collections;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.R3Bridge;

using var list = new ReactiveList<Product>();

// Convert the collection stream to an R3 Observable.
R3.Observable<ReactiveList.Core.CacheNotify<Product>> r3Stream = list.Stream.AsR3Observable();

// Convert an R3 filter stream to an IObservable<Func<Product, bool>> for a live view.
R3.Observable<Func<Product, bool>> r3Filter = R3.Observable.Return<Func<Product, bool>>(p => p.IsActive);
using var view = list.CreateView(r3Filter.AsPrimitivesSignal(), Sequencer.Immediate, throttleMs: 0);

public sealed record Product(string Name, bool IsActive);
```

Convert streams once at the edge of a module and keep the inner pipeline in one reactive model.

## Core concepts

### Change streams

Every collection exposes a `Stream` property:

```csharp
IObservable<CacheNotify<T>> Stream { get; }
```

You subscribe to `Stream`, and the collection pushes a `CacheNotify<T>` value each time its contents change.

### CacheNotify

A cache notification (`CacheNotify<T>`) describes one change to a collection. A pooled batch (`PooledBatch<T>`) rents an array from `ArrayPool<T>` so large adds and removals avoid extra heap allocations.

| Member | Meaning |
| --- | --- |
| `Action` | The `CacheAction` that occurred (`Added`, `Removed`, `Updated`, `Moved`, `Refreshed`, `Cleared`, `BatchOperation`, `BatchAdded`, `BatchRemoved`, or `Reset`). `Reset` means the contents were replaced as a whole: it is raised when a deferral ends with changes, and on `VersionedStream` after a replace, an edit, a silent clear or a removal by predicate. A `Reset` without a snapshot tells the consumer to copy the source again. |
| `Item` | The affected item for single-item operations. |
| `Batch` | The `PooledBatch<T>` for batch operations. Call `AutoDisposeBatches()` or dispose the batch after reading it. |
| `CurrentIndex` | The item's new index, or `-1` when no index applies. |
| `PreviousIndex` | The item's old index for move operations, or `-1` when not applicable. |
| `Previous` | The replaced item for update operations. |

### ChangeSet

A change set (`ChangeSet<T>`) is a read-only list of `Change<T>` entries for step-by-step diff processing. Call `ToChangeSets()` on `Stream` or `Connect()` on a collection to receive change sets.

Each `Change<T>` carries a `ChangeReason` (`Add`, `Remove`, `Update`, `Move`, `Refresh`, or `Clear`) along with current and previous items and indexes. `ChangeSet<T>` exposes `Count`, `Adds`, `Removes`, `Updates`, `Moves`, and `AsSpan()`.

## Collections

### `ReactiveList<T>`

`ReactiveList<T>` is a thread-safe observable list. It implements `IList<T>`, `IList`, `IReadOnlyList<T>`, `INotifyCollectionChanged`, `INotifyPropertyChanged`, and `IDisposable`.

| Member group | Key members |
| --- | --- |
| Constructors | `new ReactiveList<T>()`, `new ReactiveList<T>(IEnumerable<T>)`, `new ReactiveList<T>(T)` |
| State and binding | `Count`, `Items` (`ReadOnlyObservableCollection<T>`), `Version`, `IsDisposed` |
| Streams | `Stream`, `Added`, `Removed`, `Changed`, `CurrentItems` |
| Single-item edits | `Add`, `Insert`, `Remove`, `RemoveAt`, `Move`, `Update`, `this[int]` |
| Bulk edits | `AddRange` (`IEnumerable<T>` or `ReadOnlySpan<T>`), `InsertRange`, `RemoveRange`, `RemoveMany`, `ReplaceAll`, `Clear`, `ClearWithoutDeallocation`, `Edit` |
| Snapshots | `ToArray`, `CopyTo`, `AsMemory`, `AsSpan`, `GetEnumerator` |

### `Reactive2DList<T>`

`Reactive2DList<T>` is a list of `ReactiveList<T>` rows for grids, tables, and matrices. It implements `IReactiveList<ReactiveList<T>>`.

It adds row and cell helpers to the list members: `AddToInner`, `GetItem`, `SetItem`, `Insert`, `RemoveFromInner`, `ClearInner`, `Flatten`, and `TotalCount`.

### `QuaternaryList<T>`

`QuaternaryList<T>` splits items across four internal shards, which are separate buckets with their own reader/writer locks. Sharding lowers lock contention and reduces allocation pressure on large batches.

You can attach a secondary index to a `QuaternaryList<T>`. A secondary index maps each item to a lookup key, such as category or venue, so you can read matching items or build filtered views without scanning every shard.

| Member group | Key members |
| --- | --- |
| Mutations | `Add`, `AddRange`, `Remove`, `RemoveRange`, `RemoveMany`, `ReplaceAll`, `Edit`, `Clear` |
| Reads | `Count`, `Contains`, `CopyTo`, `Snapshot`, `ToArray`, `Stream`, `Version` |
| Secondary indexes | `AddIndex`, `GetItemsBySecondaryIndex`, `ItemMatchesSecondaryIndex`, `FilterBySecondaryIndex`, `CreateViewBySecondaryIndex`, `CreateDynamicViewBySecondaryIndex` |

### `QuaternaryDictionary<TKey, TValue>`

`QuaternaryDictionary<TKey, TValue>` is a four-shard observable dictionary for key-value caches, concurrent reads, bulk updates, and value-indexed queries.

| Member group | Key members |
| --- | --- |
| Mutations | `Add`, `TryAdd`, `AddOrUpdate`, `AddRange`, `Remove`, `RemoveKeys`, `RemoveMany`, `Edit`, `Clear`, `this[TKey]` |
| Reads | `Count`, `ContainsKey`, `TryGetValue`, `Lookup`, `Keys`, `Values`, `CopyTo`, `Stream`, `Version` |
| Secondary indexes | `AddValueIndex`, `GetValuesBySecondaryIndex`, `ValueMatchesSecondaryIndex`, `FilterBySecondaryIndex`, `CreateViewBySecondaryIndex`, `CreateDynamicViewBySecondaryIndex` |

### Low-level shard containers

`QuadList<T>` and `QuadDictionary<TKey, TValue>` are the single-shard storage types used inside the quaternary collections. Application code should normally use `QuaternaryList<T>` or `QuaternaryDictionary<TKey, TValue>`.

### Deferring notifications

`DeferNotifications()` groups several writes into one notification. It is available on `ReactiveList<T>`, `Reactive2DList<T>`, `QuaternaryList<T>` and `QuaternaryDictionary<TKey, TValue>`.

```csharp
using ReactiveList.Collections;

using var prices = new ReactiveList<decimal>();

using (prices.DeferNotifications())
{
    prices.Add(10.5m);
    prices.Add(11.0m);
    prices.RemoveAt(0);
}

// Subscribers receive one Reset whose batch holds the final items.
```

Reads see each write as soon as it commits. Scopes nest, and the collection publishes when the last scope closes. A scope with no changes publishes nothing.

### Versioned snapshots

`IVersionedSnapshotSource<T>` lets you copy a collection and then follow its changes without missing one or applying one twice. `ReactiveList<T>`, `Reactive2DList<T>`, `QuaternaryList<T>` and `QuaternaryDictionary<TKey, TValue>` implement it.

| Member | Meaning |
| --- | --- |
| `VersionedStream` | Each change as a `VersionedNotification<T>`, which pairs the `CacheNotify<T>` with the version that change produced. |
| `CopyVersioned(out long version)` | A copy of the items and the version that copy matches. |

Subscribe to `VersionedStream` first, then call `CopyVersioned`. Ignore any notification whose version is at most the version of the copy, because the copy already includes it.

```csharp
using ReactiveList.Collections;
using ReactiveUI.Primitives;

using var source = new ReactiveList<int>([1, 2, 3]);
long copied = long.MaxValue;

using var subscription = source.VersionedStream.Subscribe(change =>
{
    if (change.Version > Volatile.Read(ref copied))
    {
        // Apply change.Notification to your own copy.
    }
});

var items = source.CopyVersioned(out var version);
Volatile.Write(ref copied, version);
```

The sample drops changes that arrive before the copy is recorded. Queue them instead when writers run on other threads.

### Source options

If the items in a source never change in place, create it with `Options = new() { ItemsAreImmutable = true }`. Views then ignore refresh notifications. Replacing an item still updates every view.

## Views

A view is a disposable, read-only projection over a collection. It listens to the source stream, marshals updates onto your chosen sequencer or scheduler, and exposes a bindable `Items` collection (`ReadOnlyObservableCollection<T>`) or `Groups` collection. Always dispose a view when its screen or workflow closes.

| View type | Purpose |
| --- | --- |
| `ReactiveView<T>` | Live filtered view built from a stream and initial snapshot. |
| `FilteredReactiveView<T>` | List view filtered by a fixed predicate. |
| `DynamicFilteredReactiveView<T>` | List view whose filter predicate comes from an `IObservable<Func<T, bool>>`. |
| `DynamicReactiveView<T>` | Search or query view driven by an observable query value. |
| `SortedReactiveView<T>` | List view kept in sorted order using an `IComparer<T>` or key selector. |
| `GroupedReactiveView<T, TKey>` | Grouped view exposing `ReactiveGroup<TKey, T>` collections by key. |
| `SecondaryIndexReactiveView<TKey, TValue>` | Dictionary view backed by a named secondary index. |
| `DynamicSecondaryIndexReactiveView<T, TKey>` | List secondary-index view driven by observable keys. |
| `DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue>` | Dictionary secondary-index view driven by observable keys. |

### Disabling view throttling

Views throttle rapid updates for 50 milliseconds by default to protect UI threads during bursts. Pass `throttleMs: 0` (or `TimeSpan.Zero` on view constructors) when you want immediate updates with no timer delay.

```csharp
using ReactiveList;
using ReactiveList.Collections;
using ReactiveUI.Primitives.Concurrency;

using var list = new ReactiveList<int>([4, 1, 3, 2]);
using var sorted = list.SortBy(Comparer<int>.Default, Sequencer.Immediate, throttleMs: 0);

list.Edit(items =>
{
    _ = items.Remove(2);
    items.Add(5);
});

// sorted.Items is [1, 3, 4, 5] right away.
```

> [!NOTE]
> Passing `throttleMs: 0` removes the view timer, not the source's own delivery model. Quaternary collections still publish notifications through their background channel.

### Batch reset limit

Every view has a `BatchResetLimit` property. When one applied batch changes more items than the limit, the view updates its collection and then raises a single reset, not one notification per item. The default is `int.MaxValue`, so each changed item raises its own notification.

```csharp
using var sorted = list.SortBy(Comparer<int>.Default, Sequencer.Default);
sorted.BatchResetLimit = 100;
```

A lower limit helps UI lists that redraw faster from one reset than from hundreds of single changes.

### Filtered view order

A filtered view lists items in the order of its source. An item that starts to match after an update takes its source position.

### Secondary-index and dynamic search views

```csharp
using ReactiveList;
using ReactiveList.Collections;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Signals;

using var products = new QuaternaryList<Product>();
products.AddIndex("ByCategory", static product => product.Category);

using var active = products.CreateView(static product => product.IsActive, Sequencer.Default);
using var grouped = products.GroupBy(static product => product.Category, Sequencer.Default);
using var hardware = products.CreateViewBySecondaryIndex("ByCategory", "Hardware", Sequencer.Default);

using var query = new BehaviorSignal<string>("saw");
using var search = products.CreateView(
    query,
    static (text, product) => product.Name.Contains(text, StringComparison.OrdinalIgnoreCase),
    Sequencer.Default);

public sealed record Product(string Name, string Category, bool IsActive);
```

## Live queries

Import `ReactiveList.Queries`, or `ReactiveList.Reactive.Queries` for the System.Reactive package. Start with a reactive collection's `Live` property and finish with a view or a stream:

```csharp
using ReactiveList.Collections;
using ReactiveList.Queries;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Signals;

using var orders = new ReactiveList<Order>();
using var latestOpenOrders = orders.Live
    .Where(static order => order.IsOpen)
    .OrderByDescending(static order => order.Id)
    .Take(20)
    .ToView(Sequencer.Default);

var openCount = orders.Live.Count(static order => order.IsOpen);
using var countSubscription = openCount.Subscribe(Console.WriteLine);

orders.Add(new(1, IsOpen: true));

public sealed record Order(int Id, bool IsOpen);
```

The view uses one subscription to the source for filtering, sorting and the window. `Count`, `Any`, `Contains` and dictionary `ObserveValue` report the current result when you subscribe and emit again only when it changes. `SelectMany` merges one observable per matching item and detaches it when that item leaves the query.

Query syntax works too, and each clause maps to one operator. A chain of `where`, `orderby`, `Skip`, `Take` and `select` still plans onto one view with one source subscription:

```csharp
var page = from order in orders.Live
           where order.IsOpen
           orderby order.Id descending
           select order.Id;
using var ids = page.ToView(Sequencer.Default);

var byStatus = from order in orders.Live
               orderby order.Id
               group order.Id by order.IsOpen;
using var groups = byStatus.ToView(Sequencer.Default);
```

- **Order:** `OrderBy`, `ThenBy` and their descending forms are stable. Items that tie keep the order of the source. A sharded source has no stable order, so add a final `ThenBy` on a unique key when you need an exact result.
- **Windows:** `Skip` and `Take` compose as in LINQ, so `Take(10).Skip(2)` exposes the third to the tenth item. Either takes an `IObservable<int>` and the window follows it. The view is empty until each observable emits. Moving a window changes only the items that enter or leave it.
- **Groups:** groups appear in the order their key first occurs in the query result, as `GroupBy` does in LINQ. Members keep the query order. `GroupBy(key, element)` holds a projected value in each group. A group view can be read from any thread while it changes.
- **Projections:** `Select` after `OrderBy`, `Skip` or `Take` projects what the window exposes and keeps the order and window. `Where`, `Count`, `Any`, `Contains` and `GroupBy` after such a projection see the projected items.

`LiveView` and `LiveGroupView` expose [`BatchResetLimit`](#batch-reset-limit), with the same default and meaning as the regular views. A window move larger than the limit also raises one reset.

Live queries honour [source options](#source-options) and [deferred notifications](#deferring-notifications).

## Extension methods

### `CacheNotifyExtensions`

Operators on `IObservable<CacheNotify<T>>`:

| Method | What it does |
| --- | --- |
| `WhereAction`, `WhereAdded`, `WhereRemoved` | Keeps notifications matching an action. |
| `SelectItems`, `SelectAllItems` | Extracts single items or flattens single and batch items. |
| `OnItemAdded`, `OnItemRemoved`, `OnItemUpdated`, `OnItemMoved`, `OnCleared` | Streams specific item events. |
| `BufferNotifications`, `ThrottleNotifications` | Batches or throttles notification bursts over a `TimeSpan`. |
| `ObserveOnScheduler` | Moves notifications onto an `ISequencer` or `IScheduler`. |
| `TransformItems`, `FilterItems` | Maps or filters items inside notifications. |
| `AutoDisposeBatches` | Disposes `PooledBatch<T>` instances after downstream observers finish reading them. |
| `CountByAction` | Emits running counts per `CacheAction`. |
| `ToChange`, `ToChangeSets` | Converts cache notifications into `Change<T>` or `ChangeSet<T>` values. |

### `ReactiveListExtensions`

Operators on collections and `IObservable<ChangeSet<T>>`:

| Method | What it does |
| --- | --- |
| `Connect` | Connects an `IReactiveSource<T>` to a `ChangeSet<T>` stream starting with current items. |
| `CreateView`, `SortBy`, `GroupBy` | Builds filtered, dynamic, sorted, or grouped live views. |
| `FilterDynamic`, `WhereItems` | Filters notification streams with a static or observable predicate. |
| `WhereChanges`, `WhereReason`, `SelectChanges` | Filters or projects `ChangeSet<T>` entries. |
| `OnAdd`, `OnRemove`, `OnUpdate`, `OnMove` | Streams individual items by `ChangeReason`. |
| `GroupByChanges`, `GroupingByChanges` | Groups change streams by key. |
| `AutoRefresh` | Watches `INotifyPropertyChanged` items and emits refresh changes when properties update. |

### `QuaternaryExtensions`

Operators on `QuaternaryList<T>` and `QuaternaryDictionary<TKey, TValue>`:

- `FilterBySecondaryIndex` filters notification streams by one or more index keys.
- `CreateViewBySecondaryIndex` builds a live view for fixed index keys.
- `CreateDynamicViewBySecondaryIndex` builds a live view whose index keys come from an observable sequence.

## API overview

| Category | Public types |
| --- | --- |
| Interfaces | `IReactiveSource<T>`, `IReactiveSourceWithOptions`, `IVersionedSnapshotSource<T>`, `IReactiveList<T>`, `IQuaternaryList<T>`, `IQuaternaryDictionary<TKey, TValue>`, `IReactiveView<TView, TItem>`, `IEditableList<T>`, `IGroupedObservable<TKey, TElement>`, `ISecondaryIndex<T>`, `IResettable`, `IQuad<T>` |
| Core notifications | `CacheNotify<T>`, `CacheAction`, `Change<T>`, `ChangeReason`, `ChangeSet<T>`, `PooledBatch<T>`, `VersionedNotification<T>` |
| Live queries | `LiveQuery<T>`, `OrderedLiveQuery<T>`, `WindowedLiveQuery<T>`, `GroupedLiveQuery<TKey, T>`, `LiveView<T>`, `LiveGroupView<TKey, T>`, `LiveValue<TValue>`, `LiveQueryExtensions` |
| Helpers and groups | `ReactiveGroup<TKey, T>`, `SecondaryIndex<T, TKey>`, `ReactiveSourceOptions`, `NotificationDeferral`, `EditableListWrapperPool`, `PooledEditableListWrapper<T>` |

Every class is sealed. Shared behaviour lives in static helpers, not in base classes.

## Thread safety

Every public collection method is safe to call from multiple threads:

- `ReactiveList<T>` and `Reactive2DList<T>` guard mutations and snapshots with a dedicated lock.
- `QuaternaryList<T>` and `QuaternaryDictionary<TKey, TValue>` guard each of their four shards with an independent `ReaderWriterLockSlim` and publish notifications through an unbounded channel.
- `GetEnumerator()`, `ToArray()`, `Snapshot()`, and `AsMemory()` return safe point-in-time copies.
- `Dispose` is safe to call more than once and from any thread, including from inside a notification handler.
- A view applies changes on its sequencer or scheduler. Read a view's `Items` on that same thread, as you would any `ObservableCollection<T>`.
- `AsSpan()` on `ReactiveList<T>` reads the backing storage without copying. Call `AsSpan()` only when your code guarantees no concurrent writes can happen while the span is in use.

## Performance

Choose the API that matches your workload:

| Workload | Recommended approach |
| --- | --- |
| Several related list edits | Wrap changes in `Edit(...)` or call `AddRange(...)` instead of looping over `Add(...)`. |
| Large concurrent lists | Use `QuaternaryList<T>`. |
| Concurrent key-value caches | Use `QuaternaryDictionary<TKey, TValue>`. |
| Repeated category or tag queries | Register a secondary index with `AddIndex` or `AddValueIndex`. |
| Several writes that should reach subscribers as one change | Wrap them in `using (list.DeferNotifications())`. |
| Filter, sort and page in one view | Use a [live query](#live-queries), which plans the chain onto one source subscription. |
| High-rate UI updates | Bind to a view with a UI sequencer or scheduler and keep throttling enabled. Set `BatchResetLimit` for large batches. |
| Low-level stream consumers | Chain `AutoDisposeBatches()` so rented arrays return to the pool. |

## Building and testing

Run builds and tests from the `src` folder so the .NET SDK picks up `src/global.json` and Microsoft.Testing.Platform:

```bash
cd src
dotnet restore ReactiveList.slnx
dotnet build ReactiveList.slnx -c Release --no-restore -warnaserror
dotnet test --project tests/ReactiveList.Tests/ReactiveList.Tests.csproj -c Release
dotnet test --project tests/ReactiveList.Reactive.Tests/ReactiveList.Reactive.Tests.csproj -c Release
```

Both suites compile the same test files, once against each package. They include CsCheck model tests, which run random operation sequences against each collection, view and live query and compare the result with a simple reference model.

The WPF showcase (`src/examples/ReactiveListTestApp`) and its UI test suite (`src/tests/ReactiveListTestApp.Tests`) compile on Linux, macOS, and Windows, and run on Windows.

## Core team

<table>
  <tbody>
    <tr>
      <td align="center" valign="top">
        <img width="100" height="100" src="https://github.com/ChrisPulman.png?s=150" alt="Chris Pulman">
        <br>
        <a href="https://github.com/ChrisPulman">Chris Pulman</a>
        <p>London, UK</p>
      </td>
      <td align="center" valign="top">
        <img width="100" height="100" src="https://github.com/glennawatson.png?s=150" alt="Glenn Watson">
        <br>
        <a href="https://github.com/glennawatson">Glenn Watson</a>
        <p>Melbourne, Australia</p>
      </td>
    </tr>
  </tbody>
</table>

## Contribute

ReactiveList is part of [ReactiveUI](https://github.com/reactiveui) and is released under the [MIT license](https://github.com/reactiveui/ReactiveList/blob/main/LICENSE). We welcome contributions of every size, from bug reports and documentation to features and tests.

- **Questions:** ask in [GitHub Discussions](https://github.com/reactiveui/ReactiveList/discussions).
- **Bugs and feature requests:** open a [GitHub issue](https://github.com/reactiveui/ReactiveList/issues/new/choose).
- **Larger changes:** open an issue or discussion first, so we can agree on the approach before you start.
- **Contributor guide:** read [reactiveui.net/contribute](https://www.reactiveui.net/contribute/) for [building and testing](https://www.reactiveui.net/contribute/building-and-testing/) and [pull requests](https://www.reactiveui.net/contribute/pull-requests/).

### Coding standards

Every pull request must meet these standards. The build checks most of them.

- Follow the [ReactiveUI C# style guide](https://www.reactiveui.net/contribute/software-style-guide/code-style/).
- The repository's `.editorconfig` and the StyleSharp, PerformanceSharp, SecuritySharp, and PublicApiSharp analyzers run on every build. Fix each finding in the code. Do not suppress it or relax the `.editorconfig`.
- Add tests for every bug fix and new feature.
- Document public APIs with XML documentation comments.
- Write commit messages in the [Conventional Commits](https://www.reactiveui.net/contribute/software-style-guide/commit-message-convention/) format.
- Follow the [Code of Conduct](https://github.com/reactiveui/.github/blob/main/CODE_OF_CONDUCT.md).

### Support the project

- Sponsor the maintainers on GitHub Sponsors: [reactivemarbles](https://github.com/sponsors/reactivemarbles), [glennawatson](https://github.com/sponsors/glennawatson), and [chrispulman](https://github.com/sponsors/chrispulman).
- Ask your employer to support open source, for example with the [balanced employee IP agreement](https://github.com/github/balanced-employee-ip-agreement).

## Sponsors

[JetBrains](https://www.jetbrains.com/) gives ReactiveUI's maintainers licences for its tools through its
[open source support programme](https://www.jetbrains.com/community/opensource/).
[Anthropic](https://www.anthropic.com/) supports them with [Claude](https://claude.com/) through
[Claude for Open Source](https://claude.com/contact-sales/claude-for-oss).
[OpenAI](https://openai.com/) supports them with [Codex](https://openai.com/codex/) through
[Codex for Open Source](https://developers.openai.com/community/codex-for-oss).
[Snyk](https://snyk.io/) gives the maintainers access to security tools through its
[Secure Developer Program](https://snyk.io/open-source/).

[![JetBrains](https://raw.githubusercontent.com/reactiveui/website/main/docs/images/sponsors/jetbrains.svg)](https://www.jetbrains.com/)
[![Claude by Anthropic](https://raw.githubusercontent.com/reactiveui/website/main/docs/images/sponsors/claude.svg)](https://claude.com/)
[![OpenAI](https://raw.githubusercontent.com/reactiveui/website/main/docs/images/sponsors/openai.svg)](https://openai.com/codex/)
[![Sponsored by Snyk](https://raw.githubusercontent.com/reactiveui/website/e37a112f97ea2e9ea54b21bb7ed9e56df034d618/docs/images/sponsors/snyk.svg)](https://snyk.io/)

See [our sponsors](https://www.reactiveui.net/sponsors/) for more information.
JetBrains, Claude, Anthropic, OpenAI and Codex names and logos are trademarks of their respective owners.
Snyk and the Snyk logo are trademarks of Snyk Ltd.
