// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A read-only, observable view of the groups a live query forms.</summary>
/// <typeparam name="TKey">The type of the grouping key.</typeparam>
/// <typeparam name="T">The type of elements in the groups.</typeparam>
[System.Diagnostics.DebuggerDisplay("LiveGroupView: {Count}")]
public sealed class LiveGroupView<TKey, T> :
    IReadOnlyDictionary<TKey, IReadOnlyList<T>>,
    INotifyCollectionChanged,
    INotifyPropertyChanged,
    IReactiveView<LiveGroupView<TKey, T>, ReactiveGroup<TKey, T>>
    where TKey : notnull
    where T : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The engine that owns the groups and the source subscription.</summary>
    private readonly ILiveGroupCore<TKey, T> _core;

    /// <summary>Initializes a new instance of the <see cref="LiveGroupView{TKey, T}"/> class.</summary>
    /// <param name="core">The engine that owns the groups and the source subscription.</param>
    internal LiveGroupView(ILiveGroupCore<TKey, T> core) => _core = core;

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(_relays, this, _core.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _core.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets or sets the size above which one applied batch of the group members raises a single reset instead of one notification per item.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>The default is <see cref="int.MaxValue"/>, so every changed item raises its own notification.</remarks>
    public int BatchResetLimit
    {
        get => _core.ResetLimit;
        set
        {
            ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(value);
            _core.ResetLimit = value;
        }
    }

    /// <summary>Gets the number of groups.</summary>
    public int Count => _core.Count;

    /// <summary>Gets the collection of groups for UI binding.</summary>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups => _core.Groups;

    /// <summary>Gets the collection of groups for UI binding. This is an alias for <see cref="Groups"/>.</summary>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Items => Groups;

    /// <summary>Gets the keys of all groups.</summary>
    public IEnumerable<TKey> Keys => _core.SnapshotKeys();

    /// <summary>Gets the member lists of all groups.</summary>
    public IEnumerable<IReadOnlyList<T>> Values => _core.SnapshotValues();

    /// <summary>Gets the items in the specified group.</summary>
    /// <param name="key">The group key.</param>
    /// <returns>The items in the group.</returns>
    public IReadOnlyList<T> this[TKey key] => _core.GetItems(key);

    /// <summary>Determines whether the view contains a group with the specified key.</summary>
    /// <param name="key">The key to locate.</param>
    /// <returns><see langword="true"/> when the view contains a group with the key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(TKey key) => _core.ContainsKey(key);

    /// <summary>Gets the items in the specified group, if it exists.</summary>
    /// <param name="key">The group key.</param>
    /// <param name="value">When this method returns, contains the items if the key was found, or an empty list.</param>
    /// <returns><see langword="true"/> when the view contains a group with the key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue(TKey key, out IReadOnlyList<T> value) => _core.TryGetValue(key, out value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<KeyValuePair<TKey, IReadOnlyList<T>>> GetEnumerator() =>
        ((IEnumerable<KeyValuePair<TKey, IReadOnlyList<T>>>)_core.SnapshotPairs()).GetEnumerator();

    /// <summary>Forces a rebuild of the groups from the source.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _core.Refresh();

    /// <summary>Assigns the groups collection to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the read-only observable collection of groups.</param>
    /// <returns>The current instance, to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    public LiveGroupView<TKey, T> ToProperty(Action<ReadOnlyObservableCollection<ReactiveGroup<TKey, T>>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Groups, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides the read-only observable collection of groups.</summary>
    /// <param name="collection">When this method returns, contains the read-only observable collection of groups.</param>
    /// <returns>The current instance.</returns>
    public LiveGroupView<TKey, T> ToProperty(out ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> collection)
    {
        collection = Groups;
        return this;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _core.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
