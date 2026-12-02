# Migrating from v5 or v6 to v7

Version 7 adopts ReactiveUI namespace standards and targets `.NET 10`, `.NET 11`, and `.NET Framework 4.7` to `4.8.1`. The NuGet package names stay `ReactiveList` and `ReactiveList.Reactive`.

## Steps

1. Update your `using` directives to the new root namespaces in the table below.
2. Rebuild your project before changing any logic. Almost every upgrade error is a namespace import.
3. Work through the breaking changes below.
4. Keep `ReactiveList` and `ReactiveList.Reactive` in separate assemblies when possible. Referencing both in one file puts two `Subscribe` extension methods in scope.

## Namespaces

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

Version 7 also adds `ReactiveList.Queries` and `ReactiveList.Reactive.Queries` for live queries.

## Breaking changes

| Change | What to do |
| --- | --- |
| Every library class is sealed. | You cannot derive from a collection or view. Wrap one in your own type instead. |
| The abstract base class of the quaternary collections is gone. | Use `QuaternaryList<T>`, `QuaternaryDictionary<TKey, TValue>` or their interfaces. |
| `Reactive2DList<T>` does not derive from `ReactiveList<ReactiveList<T>>`. | It implements `IReactiveList<ReactiveList<T>>`, so pass it through that interface. |
| A filtered view always lists items in source order. | An item that starts to match after an update goes to its source position, not to the end. Remove any code that relied on the old position. |
| Some parameter names changed to match their interfaces. | Update calls that use named arguments. |

## New features

The [README](../README.md) describes each of these:

- Live queries, started from a collection's `Live` property.
- `DeferNotifications()`, which groups several writes into one notification.
- `IVersionedSnapshotSource<T>`, which pairs a copy of a collection with the version it matches.
- `BatchResetLimit` on views.
- `ReactiveSourceOptions.ItemsAreImmutable`.
