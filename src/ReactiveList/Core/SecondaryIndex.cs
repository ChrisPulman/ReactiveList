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
/// <remarks>
/// The index is a multiset: an item added twice is returned twice by <see cref="Lookup(TKey)"/> and must be removed twice.
/// The key is computed when an item is added. If an item's key changes afterwards, <see cref="OnRemoved(T)"/> still finds
/// and removes the stale entry, but lookups reflect the key the item had when it was added.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("SecondaryIndex: {_shards}")]
public sealed class SecondaryIndex<T, TKey>(Func<T, TKey> selector) : ISecondaryIndex<T>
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

    /// <summary>The hash buckets used to partition indexed values; each key maps to its items and their multiplicities.</summary>
    private readonly Dictionary<TKey, Bucket>[] _shards =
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
            AddToBucket(DictionaryCompat.GetOrAdd(_shards[s], key), _shards[s], key, new(item));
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
            if (RemoveFromShard(_shards[s], key, new(item)))
            {
                return;
            }
        }

        RemoveUnderStaleKey(new(item));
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
    /// <returns>An enumerable of items matching the key, repeating an item once per copy.</returns>
    public IEnumerable<T> Lookup(TKey key)
    {
        var s = GetShardIndex(key);
        lock (_locks[s])
        {
            if (!_shards[s].TryGetValue(key, out var bucket))
            {
                return [];
            }

            var result = new T[bucket.Total];
            bucket.CopyTo(result);
            return result;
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
    public bool MatchesKey(T item, object key) => key is TKey typedKey && MatchesTypedKey(item, typedKey);

    /// <summary>Determines whether the item's key equals <paramref name="key"/> without boxing the key.</summary>
    /// <param name="item">The item whose key should be compared.</param>
    /// <param name="key">The key to compare against.</param>
    /// <returns><see langword="true"/> if the item's key matches the specified key; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MatchesTypedKey(T item, TKey key) => EqualityComparer<TKey>.Default.Equals(selector(item), key);

    /// <summary>Calculates the shard index for the specified key.</summary>
    /// <param name="item">The key for which to compute the shard index.</param>
    /// <returns>An integer representing the zero-based index of the shard to which the key is assigned. The value ranges from 0
    /// to 3.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetShardIndex(TKey item) => ShardHash.GetShardIndex4(item);

    /// <summary>Adds one copy of an item to a bucket; a bucket that stays empty because hashing the item threw is dropped again.</summary>
    /// <param name="bucket">The bucket for the key, created if it was missing.</param>
    /// <param name="shard">The shard dictionary, which the caller has locked.</param>
    /// <param name="key">The key of the bucket.</param>
    /// <param name="item">The item to add.</param>
    private static void AddToBucket(Bucket bucket, Dictionary<TKey, Bucket> shard, TKey key, ItemKey item)
    {
        var added = false;
        try
        {
            bucket.Add(item);
            added = true;
        }
        finally
        {
            if (!added && bucket.Total == 0)
            {
                _ = shard.Remove(key);
            }
        }
    }

    /// <summary>Removes one copy of an item from the bucket of a key, dropping the bucket when it empties.</summary>
    /// <param name="shard">The shard dictionary, which the caller has locked.</param>
    /// <param name="key">The key whose bucket holds the item.</param>
    /// <param name="item">The item to remove.</param>
    /// <returns><see langword="true"/> when a copy was found and removed.</returns>
    private static bool RemoveFromShard(Dictionary<TKey, Bucket> shard, TKey key, ItemKey item)
    {
        if (!shard.TryGetValue(key, out var bucket) || !bucket.TryRemove(item))
        {
            return false;
        }

        if (bucket.Total == 0)
        {
            _ = shard.Remove(key);
        }

        return true;
    }

    /// <summary>Finds and removes one copy of an item whose key changed after it was added.</summary>
    /// <param name="item">The item to remove.</param>
    private void RemoveUnderStaleKey(ItemKey item)
    {
        for (var s = 0; s < ShardCount; s++)
        {
            lock (_locks[s])
            {
                foreach (var pair in _shards[s])
                {
                    if (!pair.Value.Contains(item))
                    {
                        continue;
                    }

                    _ = RemoveFromShard(_shards[s], pair.Key, item);
                    return;
                }
            }
        }
    }

    /// <summary>Wraps an item so it can key a dictionary even when <typeparamref name="T"/> allows null.</summary>
    /// <param name="Value">The wrapped item.</param>
    private readonly record struct ItemKey(T Value)
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(ItemKey other) => EqualityComparer<T>.Default.Equals(Value, other.Value);

        /// <inheritdoc/>
        public override int GetHashCode() => Value is null ? 0 : EqualityComparer<T>.Default.GetHashCode(Value);
    }

    /// <summary>Holds the items stored under one key together with how often each occurs.</summary>
    private sealed class Bucket
    {
        /// <summary>The number of copies of each distinct item.</summary>
        private readonly Dictionary<ItemKey, int> _items = [];

        /// <summary>Gets the number of stored copies, counting duplicates.</summary>
        internal int Total { get; private set; }

        /// <summary>Adds one copy of an item.</summary>
        /// <param name="item">The item to add.</param>
        internal void Add(ItemKey item)
        {
            DictionaryCompat.Increment(_items, item);
            Total++;
        }

        /// <summary>Removes one copy of an item.</summary>
        /// <param name="item">The item to remove.</param>
        /// <returns><see langword="true"/> when a copy was found and removed.</returns>
        internal bool TryRemove(ItemKey item)
        {
            if (!_items.TryGetValue(item, out var count))
            {
                return false;
            }

            if (count > 1)
            {
                _items[item] = count - 1;
            }
            else
            {
                _ = _items.Remove(item);
            }

            Total--;
            return true;
        }

        /// <summary>Determines whether at least one copy of an item is stored.</summary>
        /// <param name="item">The item to find.</param>
        /// <returns><see langword="true"/> when a copy exists.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Contains(ItemKey item) => _items.ContainsKey(item);

        /// <summary>Copies every stored item, repeating an item once per copy.</summary>
        /// <param name="destination">An array with room for <see cref="Total"/> items.</param>
        internal void CopyTo(T[] destination)
        {
            var offset = 0;
            foreach (var pair in _items)
            {
                for (var i = 0; i < pair.Value; i++)
                {
                    destination[offset] = pair.Key.Value;
                    offset++;
                }
            }
        }
    }
}
