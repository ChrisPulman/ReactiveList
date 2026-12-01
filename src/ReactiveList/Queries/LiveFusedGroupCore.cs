// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Groups the output of a fused query. Each change of the output touches only the group it affects, and the group objects of keys that
/// persist stay attached to bindings. Groups appear in the order their keys first occur in the output, as LINQ orders them, and members
/// follow the output's order. For a sharded source the output order is the order its entries were applied, so the groups follow it.
/// The dictionary members can be read from any thread while the source changes.
/// </summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="TIn">The item type of the query output.</typeparam>
/// <typeparam name="T">The member type.</typeparam>
internal sealed class LiveFusedGroupCore<TKey, TIn, T> : ILiveGroupCore<TKey, T>
    where TKey : notnull
    where TIn : notnull
    where T : notnull
{
    /// <summary>The query output being grouped.</summary>
    private readonly ILiveViewCore<TIn> _flat;

    /// <summary>Extracts the grouping key.</summary>
    private readonly Func<TIn, TKey> _keySelector;

    /// <summary>Extracts the member from an item of the output.</summary>
    private readonly Func<TIn, T> _elementSelector;

    /// <summary>Guards what readers see of the groups.</summary>
    private readonly Lock _readGate = new();

    /// <summary>The group for each key.</summary>
    private readonly Dictionary<TKey, LiveGroupSlot<TKey, T>> _slots = [];

    /// <summary>The groups in the order they are exposed.</summary>
    private readonly List<LiveGroupSlot<TKey, T>> _ordered = [];

    /// <summary>The groups in the order they are exposed, as a collection that bindings observe.</summary>
    private readonly ObservableCollection<ReactiveGroup<TKey, T>> _groupCollection = [];

    /// <summary>The key of every item of the output, in output order.</summary>
    private readonly List<TKey> _keys = [];

    /// <summary>The keys already seen while ordering the groups.</summary>
    private readonly HashSet<TKey> _seen = [];

    /// <summary>The keys in the order of their first occurrence.</summary>
    private readonly List<TKey> _desired = [];

    /// <summary>Non-zero while a thread is applying a change to the groups.</summary>
    private int _busy;

    /// <summary>Non-zero when the groups must be rebuilt from the output.</summary>
    private int _full;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Whether a change may have altered the order in which the keys first occur.</summary>
    private bool _orderDirty;

    /// <summary>Initializes a new instance of the <see cref="LiveFusedGroupCore{TKey, TIn, T}"/> class.</summary>
    /// <param name="flat">The query output being grouped.</param>
    /// <param name="keySelector">Extracts the grouping key.</param>
    /// <param name="elementSelector">Extracts the member from an item of the output.</param>
    internal LiveFusedGroupCore(ILiveViewCore<TIn> flat, Func<TIn, TKey> keySelector, Func<TIn, T> elementSelector)
    {
        _flat = flat;
        _keySelector = keySelector;
        _elementSelector = elementSelector;
        Groups = new(_groupCollection);
        CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(_groupCollection);
        Volatile.Write(ref _full, 1);
        flat.Storage.CollectionChanged += OnFlatChanged;
        DrainFull();
    }

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups { get; }

    /// <inheritdoc/>
    public int Count
    {
        get
        {
            lock (_readGate)
            {
                return _slots.Count;
            }
        }
    }

    /// <inheritdoc/>
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges => _flat.PropertyChanges;

    /// <inheritdoc/>
    public bool ContainsKey(TKey key)
    {
        lock (_readGate)
        {
            return _slots.ContainsKey(key);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> GetItems(TKey key)
    {
        if (TryGetValue(key, out var members))
        {
            return members;
        }

        throw new KeyNotFoundException("The view has no group with the key.");
    }

    /// <inheritdoc/>
    public bool TryGetValue(TKey key, out IReadOnlyList<T> value)
    {
        LiveGroupSlot<TKey, T>? slot;
        lock (_readGate)
        {
            _ = _slots.TryGetValue(key, out slot);
        }

        if (slot is not null)
        {
            value = slot.Reader;
            return true;
        }

        value = [];
        return false;
    }

    /// <inheritdoc/>
    public TKey[] SnapshotKeys()
    {
        lock (_readGate)
        {
            var keys = new TKey[_ordered.Count];
            for (var i = 0; i < keys.Length; i++)
            {
                keys[i] = _ordered[i].Group.Key;
            }

            return keys;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<T>[] SnapshotValues()
    {
        lock (_readGate)
        {
            var values = new IReadOnlyList<T>[_ordered.Count];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = _ordered[i].Reader;
            }

            return values;
        }
    }

    /// <inheritdoc/>
    public KeyValuePair<TKey, IReadOnlyList<T>>[] SnapshotPairs()
    {
        lock (_readGate)
        {
            var pairs = new KeyValuePair<TKey, IReadOnlyList<T>>[_ordered.Count];
            for (var i = 0; i < pairs.Length; i++)
            {
                pairs[i] = new(_ordered[i].Group.Key, _ordered[i].Reader);
            }

            return pairs;
        }
    }

    /// <inheritdoc/>
    public void Refresh()
    {
        _flat.Refresh();
        Volatile.Write(ref _full, 1);
        DrainFull();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _flat.Storage.CollectionChanged -= OnFlatChanged;
        _flat.Dispose();
    }

    /// <summary>Applies one change of the query output to the groups.</summary>
    /// <param name="sender">The output collection.</param>
    /// <param name="e">The change.</param>
    private void OnFlatChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
        {
            try
            {
                ApplyOrRebuild(e);
            }
            finally
            {
                _ = Interlocked.Exchange(ref _busy, 0);
            }
        }
        else
        {
            // Another thread is changing the groups. It rebuilds them from the output once it is done, which includes this change.
            Volatile.Write(ref _full, 1);
        }

        DrainFull();
    }

    /// <summary>Rebuilds the groups while a rebuild is requested and no other thread is changing them.</summary>
    private void DrainFull()
    {
        while (Volatile.Read(ref _full) != 0 && Volatile.Read(ref _disposed) == 0 && Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
        {
            try
            {
                Volatile.Write(ref _full, 0);
                Regroup();
            }
            finally
            {
                _ = Interlocked.Exchange(ref _busy, 0);
            }
        }
    }

    /// <summary>Applies a change to the groups, or rebuilds them when the change cannot be applied exactly.</summary>
    /// <param name="e">The change.</param>
    private void ApplyOrRebuild(NotifyCollectionChangedEventArgs e)
    {
        if (Volatile.Read(ref _full) != 0)
        {
            Volatile.Write(ref _full, 0);
            Regroup();
            return;
        }

        if (!TryApply(e))
        {
            Regroup();
            return;
        }

        if (_orderDirty)
        {
            ReorderGroups();
        }
    }

    /// <summary>Applies a change of one position or a few positions to the groups it affects.</summary>
    /// <param name="e">The change.</param>
    /// <returns><see langword="false"/> when the change names positions the groups do not hold, so they must be rebuilt.</returns>
    private bool TryApply(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => TryApplyAdd(e),
            NotifyCollectionChangedAction.Remove => TryApplyRemove(e),
            NotifyCollectionChangedAction.Replace => TryApplyReplace(e),
            NotifyCollectionChangedAction.Move => TryApplyMove(e),
            _ => false
        };

    /// <summary>Applies items that were added to the output.</summary>
    /// <param name="e">The change.</param>
    /// <returns><see langword="false"/> when the positions do not fit the groups.</returns>
    private bool TryApplyAdd(NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not { } added || e.NewStartingIndex < 0 || e.NewStartingIndex > _keys.Count)
        {
            return false;
        }

        for (var i = 0; i < added.Count; i++)
        {
            var item = (TIn)added[i]!;
            Insert(e.NewStartingIndex + i, _keySelector(item), _elementSelector(item));
        }

        return true;
    }

    /// <summary>Applies items that were removed from the output.</summary>
    /// <param name="e">The change.</param>
    /// <returns><see langword="false"/> when the positions do not fit the groups.</returns>
    private bool TryApplyRemove(NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not { } removed || e.OldStartingIndex < 0 || e.OldStartingIndex + removed.Count > _keys.Count)
        {
            return false;
        }

        for (var i = removed.Count - 1; i >= 0; i--)
        {
            _ = RemoveAt(e.OldStartingIndex + i, out _);
        }

        return true;
    }

    /// <summary>Applies an item that replaced another in the output.</summary>
    /// <param name="e">The change.</param>
    /// <returns><see langword="false"/> when the position does not fit the groups.</returns>
    private bool TryApplyReplace(NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not { Count: 1 } replaced || (uint)e.NewStartingIndex >= (uint)_keys.Count)
        {
            return false;
        }

        Replace(e.NewStartingIndex, (TIn)replaced[0]!);
        return true;
    }

    /// <summary>Applies an item that moved within the output.</summary>
    /// <param name="e">The change.</param>
    /// <returns><see langword="false"/> when the positions do not fit the groups.</returns>
    private bool TryApplyMove(NotifyCollectionChangedEventArgs e)
    {
        if ((uint)e.OldStartingIndex >= (uint)_keys.Count || (uint)e.NewStartingIndex >= (uint)_keys.Count)
        {
            return false;
        }

        var element = RemoveAt(e.OldStartingIndex, out var key);
        Insert(e.NewStartingIndex, key, element);
        return true;
    }

    /// <summary>Counts the items before an index that have a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="index">The index.</param>
    /// <returns>The number of items before <paramref name="index"/> that have the key.</returns>
    private int CountBefore(TKey key, int index)
    {
        var count = 0;
        for (var i = 0; i < index; i++)
        {
            if (EqualityComparer<TKey>.Default.Equals(_keys[i], key))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Adds a member for an item at an output position.</summary>
    /// <param name="index">The output position.</param>
    /// <param name="key">The key of the item.</param>
    /// <param name="element">The member.</param>
    private void Insert(int index, TKey key, T element)
    {
        _keys.Insert(index, key);
        var atEnd = index == _keys.Count - 1;
        if (_slots.TryGetValue(key, out var slot))
        {
            var position = atEnd ? slot.Members.Count : CountBefore(key, index);
            slot.Members.Insert(position, element);

            // Becoming the first member of a group moves the first occurrence of its key.
            _orderDirty |= position == 0;
            return;
        }

        AddGroup(key, element);
        _orderDirty |= !atEnd;
    }

    /// <summary>Removes the member of the item at an output position.</summary>
    /// <param name="index">The output position.</param>
    /// <param name="key">Receives the key of the item.</param>
    /// <returns>The member that was removed.</returns>
    private T RemoveAt(int index, out TKey key)
    {
        key = _keys[index];
        _keys.RemoveAt(index);
        var slot = _slots[key];
        var position = index == _keys.Count ? slot.Members.Count - 1 : CountBefore(key, index);
        var element = slot.Members[position];
        if (slot.Members.Count == 1)
        {
            RemoveGroup(slot);
            return element;
        }

        slot.Members.RemoveAt(position);

        // Losing the first member of a group moves the first occurrence of its key.
        _orderDirty |= position == 0;
        return element;
    }

    /// <summary>Replaces the item at an output position.</summary>
    /// <param name="index">The output position.</param>
    /// <param name="item">The new item.</param>
    private void Replace(int index, TIn item)
    {
        var key = _keySelector(item);
        var element = _elementSelector(item);
        var oldKey = _keys[index];
        if (EqualityComparer<TKey>.Default.Equals(oldKey, key))
        {
            _slots[oldKey].Members[CountBefore(oldKey, index)] = element;
            return;
        }

        _ = RemoveAt(index, out _);
        Insert(index, key, element);
    }

    /// <summary>Creates a group with one member and exposes it last.</summary>
    /// <param name="key">The key.</param>
    /// <param name="element">The first member.</param>
    private void AddGroup(TKey key, T element)
    {
        BatchObservableCollection<T> members = new(synchronizeReads: true) { element };
        AddGroup(key, members);
    }

    /// <summary>Exposes a group last.</summary>
    /// <param name="key">The key.</param>
    /// <param name="members">The members.</param>
    private void AddGroup(TKey key, BatchObservableCollection<T> members)
    {
        LiveGroupSlot<TKey, T> slot = new(members, new(key, members), new(members));
        lock (_readGate)
        {
            _slots.Add(key, slot);
            _ordered.Add(slot);
        }

        _groupCollection.Add(slot.Group);
    }

    /// <summary>Stops exposing a group.</summary>
    /// <param name="slot">The group.</param>
    private void RemoveGroup(LiveGroupSlot<TKey, T> slot)
    {
        lock (_readGate)
        {
            _ = _slots.Remove(slot.Group.Key);
            _ = _ordered.Remove(slot);
        }

        _ = _groupCollection.Remove(slot.Group);
    }

    /// <summary>Moves the groups into the order in which their keys first occur in the output.</summary>
    private void ReorderGroups()
    {
        _orderDirty = false;
        _seen.Clear();
        _desired.Clear();
        for (var i = 0; i < _keys.Count; i++)
        {
            if (_seen.Add(_keys[i]))
            {
                _desired.Add(_keys[i]);
            }
        }

        for (var i = 0; i < _desired.Count && i < _ordered.Count; i++)
        {
            if (EqualityComparer<TKey>.Default.Equals(_ordered[i].Group.Key, _desired[i]))
            {
                continue;
            }

            var from = i + 1;
            while (from < _ordered.Count && !EqualityComparer<TKey>.Default.Equals(_ordered[from].Group.Key, _desired[i]))
            {
                from++;
            }

            if (from == _ordered.Count)
            {
                return;
            }

            var slot = _ordered[from];
            lock (_readGate)
            {
                _ordered.RemoveAt(from);
                _ordered.Insert(i, slot);
            }

            _groupCollection.Move(from, i);
        }
    }

    /// <summary>Rebuilds the groups from the query output, keeping the groups of keys that persist.</summary>
    private void Regroup()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var items = _flat.Storage.CopySnapshot();
        var buckets = new Dictionary<TKey, List<T>>();
        _keys.Clear();
        for (var i = 0; i < items.Length; i++)
        {
            var key = _keySelector(items[i]);
            _keys.Add(key);
            DictionaryCompat.GetOrAdd(buckets, key).Add(_elementSelector(items[i]));
        }

        for (var i = _ordered.Count - 1; i >= 0; i--)
        {
            if (!buckets.ContainsKey(_ordered[i].Group.Key))
            {
                RemoveGroup(_ordered[i]);
            }
        }

        foreach (var pair in buckets)
        {
            if (_slots.TryGetValue(pair.Key, out var slot))
            {
                slot.Members.ReconcileTo(pair.Value);
                continue;
            }

            BatchObservableCollection<T> members = new(synchronizeReads: true);
            for (var i = 0; i < pair.Value.Count; i++)
            {
                members.Add(pair.Value[i]);
            }

            AddGroup(pair.Key, members);
        }

        ReorderGroups();
    }
}
