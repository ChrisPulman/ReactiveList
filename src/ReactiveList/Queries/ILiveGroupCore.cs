// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The engine behind a <see cref="LiveGroupView{TKey, T}"/>.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The item type.</typeparam>
internal interface ILiveGroupCore<TKey, T> : IDisposable
    where TKey : notnull
    where T : notnull
{
    /// <summary>Gets the read-only groups.</summary>
    ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups { get; }

    /// <summary>Gets the number of groups.</summary>
    int Count { get; }

    /// <summary>Gets or sets the number of changes above which one operation raises a single reset instead of one notification per change.</summary>
    int ResetLimit { get; set; }

    /// <summary>Gets the observable stream of collection-change notifications.</summary>
    IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    IObservable<PropertyChangedEventArgs> PropertyChanges { get; }

    /// <summary>Determines whether a group exists.</summary>
    /// <param name="key">The group key.</param>
    /// <returns><see langword="true"/> when the group exists.</returns>
    bool ContainsKey(TKey key);

    /// <summary>Gets the members of a group.</summary>
    /// <param name="key">The group key.</param>
    /// <returns>The members.</returns>
    IReadOnlyList<T> GetItems(TKey key);

    /// <summary>Tries to get the members of a group.</summary>
    /// <param name="key">The group key.</param>
    /// <param name="value">The members, or an empty list.</param>
    /// <returns><see langword="true"/> when the group exists.</returns>
    bool TryGetValue(TKey key, out IReadOnlyList<T> value);

    /// <summary>Copies the group keys.</summary>
    /// <returns>The keys.</returns>
    TKey[] SnapshotKeys();

    /// <summary>Copies the group member lists.</summary>
    /// <returns>The member lists.</returns>
    IReadOnlyList<T>[] SnapshotValues();

    /// <summary>Copies the key and members of every group.</summary>
    /// <returns>The pairs.</returns>
    KeyValuePair<TKey, IReadOnlyList<T>>[] SnapshotPairs();

    /// <summary>Rebuilds the groups from the source on the calling thread.</summary>
    void Refresh();
}
