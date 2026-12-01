// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Core;
#else
namespace ReactiveList.Core;
#endif
/// <summary>Provides a thread-safe secondary index for associating items with keys derived from a selector function.</summary>
/// <typeparam name="T">The type of items to be indexed.</typeparam>
/// <typeparam name="TKey">The type of the key used for indexing. Must be non-nullable.</typeparam>
/// <param name="selector">A function that extracts the secondary key from an item.</param>
[System.Diagnostics.DebuggerDisplay("SecondaryIndex: {_shards}")]
public class SecondaryIndex<T, TKey>(Func<T, TKey> selector) : ISecondaryIndex<T>
    where TKey : notnull
{
    /// <summary>The fixed number of independently locked shards.</summary>
    private const int ShardCount = 4;

    /// <summary>The per-shard synchronization gates.</summary>
    private readonly Lock[] _locks =
    [
        new(),
        new(),
        new(),
        new()
    ];

    /// <summary>The hash buckets used to partition indexed values.</summary>
    private readonly Dictionary<TKey, HashSet<T>>[] _shards =
    [
        [],
        [],
        [],
        []
    ];

    /// <summary>Adds the specified item to the collection.</summary>
    /// <param name="item">The item to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnAdded(T item)
    {
        var key = selector(item);
        var s = GetShardIndex(key);

        lock (_locks[s])
        {
#if NET8_0_OR_GREATER
            ref var set = ref CollectionsMarshal.GetValueRefOrAddDefault(_shards[s], key, out _);
            set ??= [];
            _ = set.Add(item);
#else
            var shard = _shards[s];
            if (!shard.TryGetValue(key, out var set))
            {
                set = [];
                shard[key] = set;
            }

            _ = set.Add(item);
#endif
        }
    }

    /// <summary>Removes the specified item from the collection.</summary>
    /// <param name="item">The item to remove.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnRemoved(T item)
    {
        var key = selector(item);
        var s = GetShardIndex(key);

        lock (_locks[s])
        {
            var shard = _shards[s];
            if (!shard.TryGetValue(key, out var set))
            {
                return;
            }

            _ = set.Remove(item);
            if (set.Count == 0)
            {
                _ = shard.Remove(key);
            }
        }
    }

    /// <summary>Handles the update of an item.</summary>
    /// <param name="oldItem">The old item to remove.</param>
    /// <param name="newItem">The new item to add.</param>
    public void OnUpdated(T oldItem, T newItem)
    {
        OnRemoved(oldItem);
        OnAdded(newItem);
    }

    /// <summary>Retrieves all values associated with the specified key.</summary>
    /// <param name="key">The key to look up.</param>
    /// <returns>An enumerable of items matching the key.</returns>
    public IEnumerable<T> Lookup(TKey key)
    {
        var s = GetShardIndex(key);
        lock (_locks[s])
        {
            return _shards[s].TryGetValue(key, out var set) ? [.. set] : [];
        }
    }

    /// <summary>Removes all items from the collection.</summary>
    public void Clear()
    {
        for (var i = 0; i < ShardCount; i++)
        {
            lock (_locks[i])
            {
                _shards[i].Clear();
            }
        }
    }

    /// <summary>Determines whether the specified item's key matches the provided key object.</summary>
    /// <param name="item">The item whose key should be compared.</param>
    /// <param name="key">The key to compare against. Must be of type <typeparamref name="TKey"/>.</param>
    /// <returns><see langword="true"/> if the item's key matches the specified key; otherwise, <see langword="false"/>.</returns>
    public bool MatchesKey(T item, object key)
    {
        if (key is not TKey typedKey)
        {
            return false;
        }

        var itemKey = selector(item);
        return EqualityComparer<TKey>.Default.Equals(itemKey, typedKey);
    }

    /// <summary>Calculates the shard index for the specified key.</summary>
    /// <param name="item">The key for which to compute the shard index.</param>
    /// <returns>An integer representing the zero-based index of the shard to which the key is assigned. The value ranges from 0
    /// to 3.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetShardIndex(TKey item) => ShardHash.GetShardIndex4(item);
}
