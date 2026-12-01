// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Groups the output of a fused query. The groups are rebuilt from the query's ordered output once per applied change, keeping the group
/// objects of keys that persist so bindings stay attached. Groups appear in the order their keys were first seen; members follow the query's order.
/// </summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveFusedGroupCore<TKey, T> : ILiveGroupCore<TKey, T>
    where TKey : notnull
    where T : notnull
{
    /// <summary>The query output being grouped.</summary>
    private readonly ILiveViewCore<T> _flat;

    /// <summary>Extracts the grouping key.</summary>
    private readonly Func<T, TKey> _keySelector;

    /// <summary>The group for each key.</summary>
    private readonly Dictionary<TKey, LiveGroupSlot<TKey, T>> _slots = [];

    /// <summary>The groups in creation order.</summary>
    private readonly ObservableCollection<ReactiveGroup<TKey, T>> _groupCollection = [];

    /// <summary>The subscription to the query output's changes.</summary>
    private readonly IDisposable _subscription;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="LiveFusedGroupCore{TKey, T}"/> class.</summary>
    /// <param name="flat">The query output being grouped.</param>
    /// <param name="keySelector">Extracts the grouping key.</param>
    internal LiveFusedGroupCore(ILiveViewCore<T> flat, Func<T, TKey> keySelector)
    {
        _flat = flat;
        _keySelector = keySelector;
        Groups = new(_groupCollection);
        CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(_groupCollection);
        Regroup();
        _subscription = flat.PropertyChanges.Subscribe(_ => Regroup());
    }

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<ReactiveGroup<TKey, T>> Groups { get; }

    /// <inheritdoc/>
    public int Count => _slots.Count;

    /// <inheritdoc/>
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges => _flat.PropertyChanges;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(TKey key) => _slots.ContainsKey(key);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<T> GetItems(TKey key) => _slots[key].Members;

    /// <inheritdoc/>
    public bool TryGetValue(TKey key, out IReadOnlyList<T> value)
    {
        if (_slots.TryGetValue(key, out var slot))
        {
            value = slot.Members;
            return true;
        }

        value = [];
        return false;
    }

    /// <inheritdoc/>
    public TKey[] SnapshotKeys()
    {
        var keys = new TKey[_slots.Count];
        _slots.Keys.CopyTo(keys, 0);
        return keys;
    }

    /// <inheritdoc/>
    public IReadOnlyList<T>[] SnapshotValues()
    {
        var values = new IReadOnlyList<T>[_slots.Count];
        var index = 0;
        foreach (var slot in _slots.Values)
        {
            values[index] = slot.Members;
            index++;
        }

        return values;
    }

    /// <inheritdoc/>
    public KeyValuePair<TKey, IReadOnlyList<T>>[] SnapshotPairs()
    {
        var pairs = new KeyValuePair<TKey, IReadOnlyList<T>>[_slots.Count];
        var index = 0;
        foreach (var slot in _slots)
        {
            pairs[index] = new(slot.Key, slot.Value.Members);
            index++;
        }

        return pairs;
    }

    /// <inheritdoc/>
    public void Refresh()
    {
        _flat.Refresh();
        Regroup();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _subscription.Dispose();
        _flat.Dispose();
    }

    /// <summary>Rebuilds the groups from the query output.</summary>
    private void Regroup()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var items = _flat.Storage.CopySnapshot();
        var buckets = new Dictionary<TKey, List<T>>();
        var order = new List<TKey>();
        for (var i = 0; i < items.Length; i++)
        {
            var key = _keySelector(items[i]);
            if (!buckets.TryGetValue(key, out var bucket))
            {
                bucket = [];
                buckets[key] = bucket;
                order.Add(key);
            }

            bucket.Add(items[i]);
        }

        RemoveVanishedGroups(buckets);
        for (var i = 0; i < order.Count; i++)
        {
            var key = order[i];
            var bucket = buckets[key];
            if (_slots.TryGetValue(key, out var slot))
            {
                slot.Members.ReconcileTo(bucket);
                continue;
            }

            BatchObservableCollection<T> members = [];
            for (var j = 0; j < bucket.Count; j++)
            {
                members.Add(bucket[j]);
            }

            slot = new(members, new(key, members));
            _slots[key] = slot;
            _groupCollection.Add(slot.Group);
        }
    }

    /// <summary>Removes the groups whose key no longer occurs.</summary>
    /// <param name="buckets">The current members by key.</param>
    private void RemoveVanishedGroups(Dictionary<TKey, List<T>> buckets)
    {
        List<TKey>? gone = null;
        foreach (var key in _slots.Keys)
        {
            if (!buckets.ContainsKey(key))
            {
                (gone ??= []).Add(key);
            }
        }

        if (gone is null)
        {
            return;
        }

        for (var i = 0; i < gone.Count; i++)
        {
            _ = _groupCollection.Remove(_slots[gone[i]].Group);
            _ = _slots.Remove(gone[i]);
        }
    }
}
