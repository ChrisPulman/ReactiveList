// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif

/// <summary>Provides a grouped view over a <see cref="IReactiveList{T}"/> that automatically updates when the source list changes.</summary>
/// <typeparam name="T">The type of elements in the view.</typeparam>
/// <typeparam name="TKey">The type of the grouping key.</typeparam>
[System.Diagnostics.DebuggerDisplay("GroupedReactiveView: {Count}")]
public sealed class GroupedReactiveView<T, TKey> :
    IReadOnlyDictionary<TKey, IReadOnlyList<T>>,
    INotifyCollectionChanged,
    INotifyPropertyChanged,
    IReactiveView<GroupedReactiveView<T, TKey>, ReactiveGroup<TKey, T>>
where T : notnull
where TKey : notnull
{
    /// <summary>The engine that owns grouping and the source subscription.</summary>
    private readonly GroupedViewEngine<T, TKey> _engine;

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade, created when a handler is first added.</summary>
    private FacadeRelayState? _relays;

    /// <summary>Initializes a new instance of the <see cref="GroupedReactiveView{T, TKey}"/> class.</summary>
    /// <param name="source">The source reactive list to group.</param>
    /// <param name="keySelector">A function to extract the grouping key.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The coalescing window for updates. Zero applies them as soon as the scheduler runs.</param>
    public GroupedReactiveView(
        IReactiveList<T> source,
        Func<T, TKey> keySelector,
        ISequencer scheduler,
        TimeSpan throttle)
    {
        ArgumentExceptionHelper.ThrowIfNull(scheduler);
        _engine = new(source, keySelector);
        _engine.Start(throttle, scheduler);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(ref _relays, this, _engine.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(ref _relays, this, _engine.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets or sets the size above which one applied batch raises a single reset instead of one notification per item.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>The default is <see cref="int.MaxValue"/>, so every changed item raises its own notification.
    /// A larger batch updates the groups first and then raises one reset on the group collection and on each group that changed.</remarks>
    public int BatchResetLimit
    {
        get => _engine.ResetLimit;
        set
        {
            ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(value);
            _engine.ResetLimit = value;
        }
    }

    /// <summary>Gets the number of groups.</summary>
    public int Count => _engine.Count;

    /// <summary>Gets the collection of groups for UI binding.</summary>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups => _engine.Groups;

    /// <summary>Gets the collection of groups for UI binding. This is an alias for <see cref="Groups"/>.</summary>
    /// <remarks>This property exists to satisfy the <see cref="IReactiveView{TView, TItem}"/> interface.</remarks>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Items => Groups;

    /// <summary>Gets the keys of all groups.</summary>
    public IEnumerable<TKey> Keys => _engine.SnapshotKeys();

    /// <summary>Gets the values (item lists) of all groups.</summary>
    public IEnumerable<IReadOnlyList<T>> Values => _engine.SnapshotValues();

    /// <summary>Gets the items in the specified group.</summary>
    /// <param name="key">The group key.</param>
    /// <returns>The items in the group.</returns>
    public IReadOnlyList<T> this[TKey key] => _engine.GetItems(key);

    /// <summary>Determines whether the view contains a group with the specified key.</summary>
    /// <param name="key">The key to locate.</param>
    /// <returns>true if the view contains a group with the key; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(TKey key) => _engine.ContainsKey(key);

    /// <summary>Gets the items in the specified group, if it exists.</summary>
    /// <param name="key">The group key.</param>
    /// <param name="value">When this method returns, contains the items, if the key is found; otherwise, null.</param>
    /// <returns>true if the view contains a group with the specified key; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue(TKey key, out IReadOnlyList<T> value) => _engine.TryGetValue(key, out value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<KeyValuePair<TKey, IReadOnlyList<T>>> GetEnumerator() =>
        ((IEnumerable<KeyValuePair<TKey, IReadOnlyList<T>>>)_engine.SnapshotPairs()).GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Forces a rebuild of the grouped view from the source.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _engine.Refresh();

    /// <summary>Assigns the current collection of groups to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the current read-only observable collection of groups. Cannot be null.</param>
    /// <returns>The current instance of <see cref="GroupedReactiveView{T, TKey}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    /// <remarks>This method is typically used to bind the internal collection to an external property, such
    /// as a view model property, in a reactive UI pattern.</remarks>
    public GroupedReactiveView<T, TKey> ToProperty(Action<ReadOnlyObservableCollection<ReactiveGroup<TKey, T>>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Groups, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of groups contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of groups managed by this view.</param>
    /// <returns>The current <see cref="GroupedReactiveView{T, TKey}"/> instance.</returns>
    public GroupedReactiveView<T, TKey> ToProperty(out ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> collection)
    {
        collection = Groups;
        return this;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _engine.Dispose();
}
