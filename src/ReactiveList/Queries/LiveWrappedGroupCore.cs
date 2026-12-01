// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Presents a <see cref="GroupedReactiveView{T, TKey}"/> as the engine behind a <see cref="LiveGroupView{TKey, T}"/>.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveWrappedGroupCore<TKey, T> : ILiveGroupCore<TKey, T>
    where TKey : notnull
    where T : notnull
{
    /// <summary>The wrapped view.</summary>
    private readonly GroupedReactiveView<T, TKey> _view;

    /// <summary>Initializes a new instance of the <see cref="LiveWrappedGroupCore{TKey, T}"/> class.</summary>
    /// <param name="view">The wrapped view.</param>
    internal LiveWrappedGroupCore(GroupedReactiveView<T, TKey> view)
    {
        _view = view;
        CollectionChanges = LiveEventObservables.Collection(view);
        PropertyChanges = LiveEventObservables.Property(view);
    }

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups => _view.Groups;

    /// <inheritdoc/>
    public int Count => _view.Count;

    /// <inheritdoc/>
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges { get; }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(TKey key) => _view.ContainsKey(key);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<T> GetItems(TKey key) => _view[key];

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue(TKey key, out IReadOnlyList<T> value) => _view.TryGetValue(key, out value);

    /// <inheritdoc/>
    public TKey[] SnapshotKeys() => [.. _view.Keys];

    /// <inheritdoc/>
    public IReadOnlyList<T>[] SnapshotValues() => [.. _view.Values];

    /// <inheritdoc/>
    public KeyValuePair<TKey, IReadOnlyList<T>>[] SnapshotPairs() => [.. _view];

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _view.Refresh();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _view.Dispose();
}
