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

    /// <summary>The hash buckets used to partition indexed values; each key maps to the distinct items stored under it.</summary>
    private readonly Dictionary<TKey, HashSet<T>>[] _shards =
    [
        [],
        [],
        [],
        []
    ];

    /// <summary>The extra copies of items stored more than once, per shard, created when the first duplicate arrives.</summary>
    private Dictionary<TKey, Dictionary<ItemKey, int>>?[]? _extras;

    /// <summary>Adds the specified item to the collection.</summary>
    /// <param name="item">The item to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnAdded(T item)
    {
        var key = selector(item);
        var s = GetShardIndex(key);

        lock (_locks[s])
        {
            var shard = _shards[s];
            if (!shard.TryGetValue(key, out var set))
            {
                AddFirst(shard, key, item);
            }
            else if (!set.Add(item))
            {
                AddExtraCopy(s, key, item);
            }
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
            if (RemoveFromShard(s, key, item))
            {
                return;
            }
        }

        RemoveUnderStaleKey(item);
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
            if (!_shards[s].TryGetValue(key, out var set))
            {
                return [];
            }

            var extra = GetExtraCopies(s, key);
            var result = new T[set.Count + (extra?.Total ?? 0)];
            set.CopyTo(result);
            extra?.CopyTo(result, set.Count);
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
                Volatile.Read(ref _extras)?[i]?.Clear();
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

    /// <summary>Stores the first item under a key; nothing is stored when hashing the item throws.</summary>
    /// <param name="shard">The shard dictionary, which the caller has locked.</param>
    /// <param name="key">The key of the new bucket.</param>
    /// <param name="item">The item to add.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddFirst(Dictionary<TKey, HashSet<T>> shard, TKey key, T item)
    {
        HashSet<T> created = [];
        _ = created.Add(item);
        shard[key] = created;
    }

    /// <summary>Counts one more copy of an item that the set of its key already holds.</summary>
    /// <param name="s">The shard the key belongs to; the caller holds its gate.</param>
    /// <param name="key">The key of the item.</param>
    /// <param name="item">The item that was added again.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddExtraCopy(int s, TKey key, T item)
    {
        var extras = Volatile.Read(ref _extras);
        if (extras is null)
        {
            Dictionary<TKey, Dictionary<ItemKey, int>>?[] created = [null, null, null, null];
            _ = Interlocked.CompareExchange(ref _extras, created, null);
            extras = Volatile.Read(ref _extras)!;
        }

        var shardExtras = extras[s] ??= [];
        DictionaryCompat.Increment(DictionaryCompat.GetOrAdd(shardExtras, key), new(item));
    }

    /// <summary>Gets the extra copies stored under a key.</summary>
    /// <param name="s">The shard the key belongs to; the caller holds its gate.</param>
    /// <param name="key">The key to look up.</param>
    /// <returns>The extra copies, or <see langword="null"/> when no item under the key is stored more than once.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ExtraCopies? GetExtraCopies(int s, TKey key)
    {
        var shardExtras = Volatile.Read(ref _extras)?[s];
        return shardExtras is not null && shardExtras.TryGetValue(key, out var copies) ? new(copies) : null;
    }

    /// <summary>Removes one copy of an item from the bucket of a key, dropping the bucket when it empties.</summary>
    /// <param name="s">The shard the key belongs to; the caller holds its gate.</param>
    /// <param name="key">The key whose bucket holds the item.</param>
    /// <param name="item">The item to remove.</param>
    /// <returns><see langword="true"/> when a copy was found and removed.</returns>
    private bool RemoveFromShard(int s, TKey key, T item)
    {
        var shard = _shards[s];
        if (!shard.TryGetValue(key, out var set))
        {
            return false;
        }

        if (Volatile.Read(ref _extras) is not null && RemoveExtraCopy(s, key, item))
        {
            return true;
        }

        if (!set.Remove(item))
        {
            return false;
        }

        if (set.Count == 0)
        {
            _ = shard.Remove(key);
        }

        return true;
    }

    /// <summary>Removes one extra copy of an item, if the item is stored more than once.</summary>
    /// <param name="s">The shard the key belongs to; the caller holds its gate.</param>
    /// <param name="key">The key of the item.</param>
    /// <param name="item">The item to remove.</param>
    /// <returns><see langword="true"/> when an extra copy was found and removed.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool RemoveExtraCopy(int s, TKey key, T item)
    {
        var shardExtras = Volatile.Read(ref _extras)?[s];
        if (shardExtras is null || !shardExtras.TryGetValue(key, out var copies))
        {
            return false;
        }

        var wrapped = new ItemKey(item);
        if (!copies.TryGetValue(wrapped, out var count))
        {
            return false;
        }

        if (count > 1)
        {
            copies[wrapped] = count - 1;
            return true;
        }

        _ = copies.Remove(wrapped);
        if (copies.Count == 0)
        {
            _ = shardExtras.Remove(key);
        }

        return true;
    }

    /// <summary>Finds and removes one copy of an item whose key changed after it was added.</summary>
    /// <param name="item">The item to remove.</param>
    private void RemoveUnderStaleKey(T item)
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

                    _ = RemoveFromShard(s, pair.Key, item);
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

    /// <summary>Reads the extra copies stored under one key.</summary>
    /// <param name="Copies">How many copies beyond the first each repeated item has.</param>
    private readonly record struct ExtraCopies(Dictionary<ItemKey, int> Copies)
    {
        /// <summary>Gets the number of extra copies.</summary>
        internal int Total
        {
            get
            {
                var total = 0;
                foreach (var pair in Copies)
                {
                    total += pair.Value;
                }

                return total;
            }
        }

        /// <summary>Writes every extra copy into an array.</summary>
        /// <param name="destination">The array to fill.</param>
        /// <param name="offset">The position of the first copy.</param>
        internal void CopyTo(T[] destination, int offset)
        {
            foreach (var pair in Copies)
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
