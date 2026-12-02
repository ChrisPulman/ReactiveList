// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Maintains groups of a reactive list. Members keep arrival order when inserted and source order when rebuilt.</summary>
/// <typeparam name="T">The non-nullable element type.</typeparam>
/// <typeparam name="TKey">The non-nullable grouping key type.</typeparam>
internal sealed class GroupedViewEngine<T, TKey> : IViewMirrorSink<T>, IDisposable
    where T : notnull
    where TKey : notnull
{
    /// <summary>Drains retained source notifications into this engine.</summary>
    private readonly ViewMirrorPump<T> _pump;

    /// <summary>Extracts the grouping key for each source item.</summary>
    private readonly Func<T, TKey> _keySelector;

    /// <summary>The group for each key.</summary>
    private readonly Dictionary<TKey, GroupSlot<TKey, T>> _slots = [];

    /// <summary>The observable collection backing the public group view.</summary>
    private readonly BatchObservableCollection<ReactiveGroup<TKey, T>> _groupCollection;

    /// <summary>The observable stream of collection-change notifications, created when something first asks for it.</summary>
    private IObservable<NotifyCollectionChangedEventArgs>? _collectionChanges;

    /// <summary>Whether the batch being applied is larger than <see cref="ResetLimit"/> and is applied silently.</summary>
    private bool _quietBatch;

    /// <summary>Initializes a new instance of the <see cref="GroupedViewEngine{T, TKey}"/> class.</summary>
    /// <param name="source">The source to group.</param>
    /// <param name="keySelector">Extracts the grouping key.</param>
    internal GroupedViewEngine(IReactiveSource<T> source, Func<T, TKey> keySelector)
    {
        ArgumentExceptionHelper.ThrowIfNull(keySelector);

        _keySelector = keySelector;
        _pump = new(source);
        _groupCollection = new() { Gate = _pump.Gate };
        Groups = new(_groupCollection);
        try
        {
            // Nobody can listen yet, so the first fill raises no events.
            Rebuild(quietly: true);
        }
        catch
        {
            // The constructor throws, so nobody else can dispose the source subscription.
            _pump.Dispose();
            throw;
        }
    }

    /// <summary>Gets the observable stream of collection-change notifications.</summary>
    internal IObservable<NotifyCollectionChangedEventArgs> CollectionChanges =>
        _collectionChanges ??= FacadeNotificationHelper.ObserveCollectionChanges(_groupCollection);

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    internal IObservable<PropertyChangedEventArgs> PropertyChanges => _pump.PropertyChanges;

    /// <summary>Gets the read-only group collection.</summary>
    internal ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups { get; }

    /// <summary>Gets or sets the batch size above which one applied batch raises a single reset on each changed collection instead of one notification per change.</summary>
    internal int ResetLimit { get; set; } = int.MaxValue;

    /// <summary>Gets the number of groups.</summary>
    internal int Count => _slots.Count;

    /// <summary>Gets the retained notifications and ordered source mirror.</summary>
    private ViewChangeBuffer<T> Buffer => _pump.Buffer;

    /// <summary>Stops observing and releases retained notifications.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _pump.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchStarted(int size)
    {
        if (size <= ResetLimit)
        {
            return;
        }

        _quietBatch = true;
        _groupCollection.BeginQuiet();
        foreach (var slot in _slots.Values)
        {
            slot.Items.BeginQuiet();
        }
    }

    /// <inheritdoc/>
    public void BatchEnded()
    {
        if (!_quietBatch)
        {
            return;
        }

        _quietBatch = false;
        foreach (var slot in _slots.Values)
        {
            slot.Items.EndBatch();
        }

        _groupCollection.EndBatch();
    }

    /// <inheritdoc/>
    public void ItemsInserted(int index, int count)
    {
        for (var i = index; i < index + count; i++)
        {
            AddToGroup(Buffer.Items[i]);
        }
    }

    /// <inheritdoc/>
    public void ItemRemoved(int index, T item)
    {
        if (TryLocate(item, out var slot, out var position))
        {
            RemoveAt(slot, position);
        }
    }

    /// <inheritdoc/>
    public void ItemReplaced(int index, T previous, T current)
    {
        if (!TryLocate(previous, out var slot, out var position))
        {
            AddToGroup(current);
            return;
        }

        if (EqualityComparer<TKey>.Default.Equals(slot.Key, _keySelector(current)))
        {
            slot.Items[position] = current;
            return;
        }

        RemoveAt(slot, position);
        AddToGroup(current);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemMoved(int oldIndex, int newIndex, T item)
    {
    }

    /// <inheritdoc/>
    public void ItemRefreshed(int index, T item)
    {
        if (!TryLocate(item, out var slot, out var position))
        {
            AddToGroup(item);
            return;
        }

        if (EqualityComparer<TKey>.Default.Equals(slot.Key, _keySelector(item)))
        {
            return;
        }

        RemoveAt(slot, position);
        AddToGroup(item);
    }

    /// <inheritdoc/>
    public void MirrorCleared()
    {
        _slots.Clear();
        _groupCollection.Clear();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MirrorReset() => Rebuild(quietly: false);

    /// <summary>Starts observing the source.</summary>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Start(TimeSpan throttle, ISequencer scheduler) => _pump.Start(this, throttle, scheduler, coverSubscriptionGap: true);

    /// <summary>Rebuilds the groups from the live source on the calling thread.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Refresh() => _pump.Refresh();

    /// <summary>Determines whether a group exists.</summary>
    /// <param name="key">The group key.</param>
    /// <returns><see langword="true"/> when the group exists.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ContainsKey(TKey key) => _slots.ContainsKey(key);

    /// <summary>Gets the members of a group.</summary>
    /// <param name="key">The group key.</param>
    /// <returns>The group members.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ObservableCollection<T> GetItems(TKey key) => _slots[key].Items;

    /// <summary>Tries to get the members of a group.</summary>
    /// <param name="key">The group key.</param>
    /// <param name="value">The members, or an empty list.</param>
    /// <returns><see langword="true"/> when the group exists.</returns>
    internal bool TryGetValue(TKey key, out IReadOnlyList<T> value)
    {
        if (_slots.TryGetValue(key, out var slot))
        {
            value = slot.Items;
            return true;
        }

        value = [];
        return false;
    }

    /// <summary>Copies the group keys.</summary>
    /// <returns>The keys.</returns>
    internal TKey[] SnapshotKeys()
    {
        var keys = new TKey[_slots.Count];
        _slots.Keys.CopyTo(keys, 0);
        return keys;
    }

    /// <summary>Copies the group members.</summary>
    /// <returns>The group member lists.</returns>
    internal IReadOnlyList<T>[] SnapshotValues()
    {
        var values = new IReadOnlyList<T>[_slots.Count];
        var index = 0;
        foreach (var slot in _slots.Values)
        {
            values[index] = slot.Items;
            index++;
        }

        return values;
    }

    /// <summary>Copies the key and members of every group.</summary>
    /// <returns>The group pairs.</returns>
    internal KeyValuePair<TKey, IReadOnlyList<T>>[] SnapshotPairs()
    {
        var pairs = new KeyValuePair<TKey, IReadOnlyList<T>>[_slots.Count];
        var index = 0;
        foreach (var slot in _slots.Values)
        {
            pairs[index] = new(slot.Key, slot.Items);
            index++;
        }

        return pairs;
    }

    /// <summary>Finds an occurrence of the item in a group.</summary>
    /// <param name="slot">The group.</param>
    /// <param name="item">The item to find.</param>
    /// <returns>The index, or -1.</returns>
    private static int IndexIn(GroupSlot<TKey, T> slot, T item)
    {
        if (typeof(T).IsValueType)
        {
            return slot.Items.IndexOf(item);
        }

        for (var i = 0; i < slot.Items.Count; i++)
        {
            if (ItemComparison.SameItem(slot.Items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Rebuilds every group from the mirror.</summary>
    /// <param name="quietly">Whether to raise no events, for the first fill before anyone can listen.</param>
    private void Rebuild(bool quietly)
    {
        MirrorCleared();
        var items = Buffer.Items;
        for (var i = 0; i < items.Count; i++)
        {
            AddToGroup(items[i], quietly);
        }
    }

    /// <summary>Adds an item to the group for its key, creating the group when needed.</summary>
    /// <param name="item">The item to add.</param>
    /// <param name="quietly">Whether to raise no events.</param>
    private void AddToGroup(T item, bool quietly = false)
    {
        var key = _keySelector(item);
        if (!_slots.TryGetValue(key, out var slot))
        {
            BatchObservableCollection<T> members = new() { Gate = _pump.Gate };
            if (_quietBatch)
            {
                members.BeginQuiet();
            }

            slot = new(key, members, new(key, members));
            _slots[key] = slot;
            if (quietly)
            {
                _groupCollection.AddQuietly(slot.Group);
            }
            else
            {
                _groupCollection.Add(slot.Group);
            }
        }

        if (quietly)
        {
            slot.Items.AddQuietly(item);
            return;
        }

        slot.Items.Add(item);
    }

    /// <summary>Removes one member and drops the group when it becomes empty.</summary>
    /// <param name="slot">The group.</param>
    /// <param name="position">The member index.</param>
    private void RemoveAt(GroupSlot<TKey, T> slot, int position)
    {
        slot.Items.RemoveAt(position);
        if (slot.Items.Count != 0)
        {
            return;
        }

        _ = _slots.Remove(slot.Key);
        _ = _groupCollection.Remove(slot.Group);
    }

    /// <summary>Finds the group and index of an item, trying its current key first and scanning every group when the key changed.</summary>
    /// <param name="item">The item to find.</param>
    /// <param name="slot">The group that holds the item.</param>
    /// <param name="position">The index within the group.</param>
    /// <returns><see langword="true"/> when the item was found.</returns>
    private bool TryLocate(T item, out GroupSlot<TKey, T> slot, out int position)
    {
        if (_slots.TryGetValue(_keySelector(item), out var candidate) && IndexIn(candidate, item) is var found and >= 0)
        {
            slot = candidate;
            position = found;
            return true;
        }

        foreach (var other in _slots.Values)
        {
            var index = IndexIn(other, item);
            if (index < 0)
            {
                continue;
            }

            slot = other;
            position = index;
            return true;
        }

        slot = null!;
        position = -1;
        return false;
    }
}
