// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>A mutation recorded under the list lock and dispatched to observers outside it.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Kind">What happened.</param>
/// <param name="Sequence">The list version after the change; it orders changes for lazily created mirrors.</param>
/// <param name="Item">The single item involved.</param>
/// <param name="Previous">The replaced item for <see cref="ListChangeKind.Updated"/>.</param>
/// <param name="Added">The added items of a range, replacement or edit.</param>
/// <param name="Removed">The removed items of a range, clear, replacement or edit.</param>
/// <param name="Index">The position of the change, or -1 when unknown.</param>
/// <param name="PreviousIndex">The previous position of a moved item.</param>
/// <param name="Snapshot">The contents after the change when a mirror or stream observer needs them, otherwise <see langword="null"/>.</param>
internal readonly record struct ListChange<T>(
    ListChangeKind Kind,
    long Sequence,
    T? Item,
    T? Previous,
    T[]? Added,
    T[]? Removed,
    int Index,
    int PreviousIndex,
    T[]? Snapshot)
{
    /// <summary>Gets the contents before an edit when a stream observer needs them, otherwise <see langword="null"/>.</summary>
    public T[]? Before { get; init; }

    /// <summary>Gets whether a predicate was used to select the removed occurrences.</summary>
    public bool IsPredicateRemoval { get; init; }

    /// <summary>Gets a value indicating whether the change replaces the added and removed history.</summary>
    public bool AffectsAddedAndRemoved => Kind is not (ListChangeKind.Updated or ListChangeKind.Moved or ListChangeKind.None
        or ListChangeKind.ClearedSilent or ListChangeKind.Refresh or ListChangeKind.Complete);

    /// <summary>Gets a value indicating whether the change replaces the changed history.</summary>
    public bool AffectsChanged => Kind is not (ListChangeKind.None or ListChangeKind.ClearedSilent or ListChangeKind.Refresh or ListChangeKind.Complete);

    /// <summary>Gets this change without the whole-list snapshots, so keeping it as history does not retain the contents.</summary>
    /// <returns>The change without snapshots.</returns>
    internal ListChange<T> WithoutSnapshots() => this with { Snapshot = null, Before = null };
}
