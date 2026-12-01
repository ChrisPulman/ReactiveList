// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif
/// <summary>
/// Represents a thread-safe, sharded dictionary that distributes key-value pairs across four internal partitions for
/// improved concurrency and scalability.
/// </summary>
/// <typeparam name="TKey">The type of keys in the dictionary. Must be non-nullable.</typeparam>
/// <typeparam name="TValue">The type of values stored in the dictionary.</typeparam>
[System.Diagnostics.DebuggerDisplay("QuaternaryDictionary: {Keys}")]
[SkipLocalsInit]
public class QuaternaryDictionary<TKey, TValue> : QuaternaryBase<KeyValuePair<TKey, TValue>, TValue>, IQuaternaryDictionary<TKey, TValue>
    where TKey : notnull
{
    /// <summary>The default view throttle interval in milliseconds.</summary>
    private const int DefaultThrottleMs = 50;

    /// <summary>Initial capacity used for buffers that collect removed keys.</summary>
    private const int InitialRemovalBufferSize = 64;

    /// <summary>Multiplier applied when a removal buffer grows.</summary>
    private const int CapacityGrowthFactor = 2;

    /// <summary>Largest buffer allocated on the stack.</summary>
    private const int StackAllocationThreshold = 1024;

    /// <summary>Gets a collection containing all keys from the underlying quads.</summary>
    public ICollection<TKey> Keys
    {
        get
        {
            var result = new List<TKey>(Count);
            for (var i = 0; i < ShardCount; i++)
            {
                Locks[i].EnterReadLock();
                try
                {
                    Quads[i].CopyKeysTo(result);
                }
                finally
                {
                    Locks[i].ExitReadLock();
                }
            }

            return result;
        }
    }

    /// <summary>Gets a collection containing all values from the underlying quads.</summary>
    public ICollection<TValue> Values
    {
        get
        {
            var result = new List<TValue>(Count);
            for (var i = 0; i < ShardCount; i++)
            {
                Locks[i].EnterReadLock();
                try
                {
                    Quads[i].CopyValuesTo(result);
                }
                finally
                {
                    Locks[i].ExitReadLock();
                }
            }

            return result;
        }
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<IQuad<KeyValuePair<TKey, TValue>>> BaseQuads => Quads;

    /// <summary>Gets the typed shard containers used by the dictionary implementation.</summary>
    private QuadDictionary<TKey, TValue>[] Quads { get; } =
    [
        [],
        [],
        [],
        []
    ];

    /// <summary>Gets or sets the value associated with the specified key.</summary>
    /// <param name="key">The key whose value to get or set.</param>
    /// <returns>The value associated with the specified key.</returns>
    /// <exception cref="KeyNotFoundException">Thrown when the key is not found.</exception>
    public TValue this[TKey key]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TryGetValue(key, out var val) ? val : throw new KeyNotFoundException();

        set => AddOrUpdate(key, value);
    }

    /// <summary>Adds the specified key and value to the collection.</summary>
    /// <param name="key">The key of the element to add.</param>
    /// <param name="value">The value of the element to add.</param>
    /// <exception cref="ArgumentException">Thrown if the key already exists.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(TKey key, TValue value)
    {
        if (TryAdd(key, value))
        {
            return;
        }

        throw new ArgumentException("Key exists");
    }

    /// <summary>Adds the specified key/value pair to the collection.</summary>
    /// <param name="item">The key/value pair to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

    /// <summary>Attempts to add the specified key and value to the cache if the key does not already exist.</summary>
    /// <param name="key">The key to add.</param>
    /// <param name="value">The value to associate with the key.</param>
    /// <returns>true if the key and value were added; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryAdd(TKey key, TValue value)
    {
        var idx = GetShard(key);
        var added = false;
        Locks[idx].EnterWriteLock();
        try
        {
            if (Quads[idx].TryAdd(key, value))
            {
                if (!Indices.IsEmpty)
                {
                    NotifyIndicesAdded(value);
                }

                AddToCount(1);
                added = true;
            }
        }
        finally
        {
            Locks[idx].ExitWriteLock();
        }

        if (added)
        {
            Emit(CacheAction.Added, new(key, value));
        }

        return added;
    }

    /// <summary>Adds a new entry or updates existing value.</summary>
    /// <param name="key">The key to add or update.</param>
    /// <param name="value">The value to associate with the key.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddOrUpdate(TKey key, TValue value)
    {
        var idx = GetShard(key);
        var action = CacheAction.Updated;
        Locks[idx].EnterWriteLock();
        try
        {
            var dict = Quads[idx];

            // Use direct ref access - avoids double lookup
            ref var valueRef = ref dict.GetValueRefOrAddDefault(key, out var exists);
            var hasIndices = !Indices.IsEmpty;

            if (exists)
            {
                if (hasIndices)
                {
                    NotifyIndicesRemoved(valueRef!);
                }

                valueRef = value;
                if (hasIndices)
                {
                    NotifyIndicesAdded(value);
                }
            }
            else
            {
                valueRef = value;
                if (hasIndices)
                {
                    NotifyIndicesAdded(value);
                }

                AddToCount(1);
                action = CacheAction.Added;
            }
        }
        finally
        {
            Locks[idx].ExitWriteLock();
        }

        Emit(action, new(key, value));
    }

    /// <summary>Removes the value with the specified key from the collection.</summary>
    /// <param name="key">The key of the element to remove.</param>
    /// <returns>true if the element was removed; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(TKey key)
    {
        var idx = GetShard(key);
        TValue? removedValue = default;
        var removed = false;
        Locks[idx].EnterWriteLock();
        try
        {
            if (Quads[idx].Remove(key, out var val))
            {
                if (!Indices.IsEmpty)
                {
                    NotifyIndicesRemoved(val);
                }

                AddToCount(-1);
                removedValue = val;
                removed = true;
            }
        }
        finally
        {
            Locks[idx].ExitWriteLock();
        }

        if (removed)
        {
            Emit(CacheAction.Removed, new(key, removedValue!));
        }

        return removed;
    }

    /// <summary>Removes the specified key/value pair from the collection.</summary>
    /// <param name="item">The key/value pair to remove.</param>
    /// <returns>true if removed; otherwise, false.</returns>
    public bool Remove(KeyValuePair<TKey, TValue> item) => Contains(item) && Remove(item.Key);

    /// <summary>Attempts to retrieve the value associated with the specified key.</summary>
    /// <param name="key">The key whose value to retrieve.</param>
    /// <param name="value">When this method returns, contains the value if found.</param>
    /// <returns>true if the key was found; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#if NETFRAMEWORK
    public bool TryGetValue(TKey key, out TValue value)
#else
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
#endif
    {
        var idx = GetShard(key);
        Locks[idx].EnterReadLock();
        try
        {
            var found = Quads[idx].TryGetValue(key, out var result);
            value = result!;
            return found;
        }
        finally
        {
            Locks[idx].ExitReadLock();
        }
    }

    /// <summary>Adds a collection of key/value pairs to the cache in a single batch operation.</summary>
    /// <param name="pairs">The collection of key/value pairs to add.</param>
    public void AddRange(IEnumerable<KeyValuePair<TKey, TValue>> pairs)
    {
        if (pairs is KeyValuePair<TKey, TValue>[] array)
        {
            AddRangeCore(array);
            return;
        }

        if (pairs is IList<KeyValuePair<TKey, TValue>> list)
        {
            AddRangeCore(list);
            return;
        }

        AddRangeCore([.. pairs]);
    }

    /// <summary>Adds a secondary index for values using the specified key selector function.</summary>
    /// <typeparam name="TIndexKey">The type of the index key.</typeparam>
    /// <param name="name">The unique name of the index to add.</param>
    /// <param name="keySelector">A function that extracts the index key from a value.</param>
    public void AddValueIndex<TIndexKey>(string name, Func<TValue, TIndexKey> keySelector)
        where TIndexKey : notnull
    {
        var index = new SecondaryIndex<TValue, TIndexKey>(keySelector);

        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterReadLock();
            try
            {
                foreach (var val in Quads[i].Values)
                {
                    index.OnAdded(val);
                }
            }
            finally
            {
                Locks[i].ExitReadLock();
            }
        }

        Indices[name] = index;
    }

    /// <summary>Retrieves all values that match the specified key in the given secondary value index.</summary>
    /// <typeparam name="TIndexKey">The type of the key used to query the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to query.</param>
    /// <param name="key">The key value to search for within the specified index.</param>
    /// <returns>An enumerable collection of values that match the specified key.</returns>
    public IEnumerable<TValue> GetValuesBySecondaryIndex<TIndexKey>(string indexName, TIndexKey key)
        where TIndexKey : notnull =>
        Indices.TryGetValue(indexName, out var idx) && idx is SecondaryIndex<TValue, TIndexKey> typedIdx ? typedIdx.Lookup(key) : [];

    /// <summary>Creates a reactive view filtered by a secondary index key.</summary>
    /// <typeparam name="TIndexKey">The type of the key used in the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to filter by.</param>
    /// <param name="key">The key value to filter on.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <returns>A reactive view containing values matching the secondary index key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SecondaryIndexReactiveView<TKey, TValue> CreateViewBySecondaryIndex<TIndexKey>(
        string indexName,
        TIndexKey key,
        ISequencer scheduler)
        where TIndexKey : notnull =>
        CreateViewBySecondaryIndex(indexName, key, scheduler, DefaultThrottleMs);

    /// <summary>Creates a reactive view filtered by a secondary index key.</summary>
    /// <typeparam name="TIndexKey">The type of the key used in the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to filter by.</param>
    /// <param name="key">The key value to filter on.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttleMs">Throttle interval in milliseconds. Defaults to 50ms.</param>
    /// <returns>A reactive view containing values matching the secondary index key.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the named secondary index does not exist or has an incompatible type.</exception>
    public SecondaryIndexReactiveView<TKey, TValue> CreateViewBySecondaryIndex<TIndexKey>(
        string indexName,
        TIndexKey key,
        ISequencer scheduler,
        int throttleMs)
        where TIndexKey : notnull =>
        !Indices.TryGetValue(indexName, out var idx) || idx is not SecondaryIndex<TValue, TIndexKey>
            ? throw new InvalidOperationException($"Secondary index '{indexName}' does not exist or has incompatible type.")
            : SecondaryIndexReactiveView<TKey, TValue>.Create(
            this,
            indexName,
            key,
            scheduler,
            TimeSpan.FromMilliseconds(throttleMs));

    /// <summary>Determines whether the specified value matches the given key in the specified secondary index.</summary>
    /// <typeparam name="TIndexKey">The type of the key used in the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to use for matching.</param>
    /// <param name="value">The value to check.</param>
    /// <param name="key">The key value to match against.</param>
    /// <returns><see langword="true"/> if the value's indexed property matches the specified key; otherwise, <see langword="false"/>.</returns>
    public bool ValueMatchesSecondaryIndex<TIndexKey>(string indexName, TValue value, TIndexKey key)
        where TIndexKey : notnull =>
        Indices.TryGetValue(indexName, out var idx) && idx.MatchesKey(value, key);

    /// <summary>Determines whether the dictionary contains the specified key and value pair.</summary>
    /// <param name="item">The key/value pair to locate.</param>
    /// <returns>true if found; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(KeyValuePair<TKey, TValue> item) => TryGetValue(item.Key, out var v) && EqualityComparer<TValue>.Default.Equals(v, item.Value);

    /// <summary>Looks up the value associated with the specified key.</summary>
    /// <param name="key">The key to look up.</param>
    /// <returns>A tuple containing a boolean indicating if the key was found and the value if present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool HasValue, TValue? Value) Lookup(TKey key) => TryGetValue(key, out var value) ? (true, value) : (false, default);

    /// <summary>Removes all entries with keys in the specified collection from the dictionary.</summary>
    /// <param name="keys">The collection of keys to remove.</param>
    public void RemoveKeys(IEnumerable<TKey> keys)
    {
        ThrowHelper.ThrowIfNull(keys);

        // Fast path for arrays
        if (keys is TKey[] array)
        {
            RemoveKeysCore(array);
            return;
        }

        // Fast path for IList<TKey>
        if (keys is IList<TKey> list)
        {
            RemoveKeysCore(list);
            return;
        }

        // Slow path: materialize
        RemoveKeysCore([.. keys]);
    }

    /// <summary>Removes all entries that match the specified predicate from the dictionary.</summary>
    /// <param name="predicate">A function that returns true for entries that should be removed.</param>
    /// <returns>The number of entries removed from the dictionary.</returns>
    public int RemoveMany(Func<KeyValuePair<TKey, TValue>, bool> predicate)
    {
        ThrowHelper.ThrowIfNull(predicate);

        var totalRemoved = 0;
        var keysBuffer = ArrayPool<TKey>.Shared.Rent(InitialRemovalBufferSize);

        try
        {
            for (var i = 0; i < ShardCount; i++)
            {
                totalRemoved += RemoveManyFromShard(i, predicate, ref keysBuffer);
            }

            if (totalRemoved > 0)
            {
                AddToCount(-totalRemoved);
                Emit(CacheAction.BatchOperation, default);
            }
        }
        finally
        {
            ArrayPool<TKey>.Shared.Return(keysBuffer, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<TKey>());
        }

        return totalRemoved;
    }

    /// <summary>Performs a batch edit operation on the dictionary, ensuring only a single change notification is emitted.</summary>
    /// <param name="editAction">An action that receives the dictionary interface to perform modifications.</param>
    public void Edit(Action<IDictionary<TKey, TValue>> editAction)
    {
        ThrowHelper.ThrowIfNull(editAction);

        // Acquire all locks for the edit operation
        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterWriteLock();
        }

        try
        {
            var wrapper = new QuaternaryDictEditWrapper(this);
            editAction(wrapper);
            SetCount(GetCountUnsafe());
        }
        finally
        {
            for (var i = ShardCount - 1; i >= 0; i--)
            {
                Locks[i].ExitWriteLock();
            }
        }

        // Emit single batch notification after all changes
        Emit(CacheAction.BatchOperation, default);
    }

    /// <summary>Copies the elements of the collection to an array.</summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The starting index in the array.</param>
    /// <exception cref="ArgumentNullException">Thrown when array is null.</exception>
    public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        ThrowHelper.ThrowIfNull(array);

        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterReadLock();
            try
            {
                foreach (var kvp in Quads[i])
                {
                    array[arrayIndex] = kvp;
                    arrayIndex++;
                }
            }
            finally
            {
                Locks[i].ExitReadLock();
            }
        }
    }

    /// <summary>Determines whether the dictionary contains the specified key.</summary>
    /// <param name="key">The key to locate.</param>
    /// <returns>true if the key exists; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(TKey key) => TryGetValue(key, out _);

    /// <summary>Returns an enumerator that iterates through the collection.</summary>
    /// <returns>An enumerator for the collection.</returns>
    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterReadLock();
            try
            {
                foreach (var kvp in Quads[i])
                {
                    yield return kvp;
                }
            }
            finally
            {
                Locks[i].ExitReadLock();
            }
        }
    }

    /// <summary>Calculates the shard index for the specified key.</summary>
    /// <param name="key">The key for which to determine the shard index. Must not be null.</param>
    /// <returns>The zero-based index of the shard to which the key is assigned.</returns>
    /// <remarks>Uses golden ratio multiplication for better hash distribution across shards.
    /// The result is always a value between 0 and 3 (inclusive) for 4 shards.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetShard(TKey key)
    {
        // Use golden ratio multiplication for better hash distribution
        // Then shift right by 30 bits to get 2 bits (0-3) for 4 shards
        var hash = key.GetHashCode();
        return (int)((uint)(hash * 0x9E3779B9) >> 30);
    }

    /// <summary>Collects keys selected by a predicate into a reusable pooled buffer.</summary>
    /// <param name="dictionary">The dictionary to scan.</param>
    /// <param name="predicate">The predicate selecting entries to remove.</param>
    /// <param name="keysBuffer">The reusable pooled key buffer.</param>
    /// <returns>The number of collected keys.</returns>
    private static int CollectMatchingKeys(
        QuadDictionary<TKey, TValue> dictionary,
        Func<KeyValuePair<TKey, TValue>, bool> predicate,
        ref TKey[] keysBuffer)
    {
        var keysCount = 0;
        foreach (var item in dictionary)
        {
            if (!predicate(item))
            {
                continue;
            }

            if (keysCount >= keysBuffer.Length)
            {
                GrowKeysBuffer(ref keysBuffer, keysCount);
            }

            keysBuffer[keysCount] = item.Key;
            keysCount++;
        }

        return keysCount;
    }

    /// <summary>Grows a pooled key buffer while preserving its active contents.</summary>
    /// <param name="keysBuffer">The buffer to grow.</param>
    /// <param name="keysCount">The number of active elements to copy.</param>
    private static void GrowKeysBuffer(ref TKey[] keysBuffer, int keysCount)
    {
        var newBuffer = ArrayPool<TKey>.Shared.Rent(keysBuffer.Length * CapacityGrowthFactor);
        keysBuffer.AsSpan(0, keysCount).CopyTo(newBuffer);
        ArrayPool<TKey>.Shared.Return(keysBuffer, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<TKey>());
        keysBuffer = newBuffer;
    }

    /// <summary>Removes matching entries from one shard while its write lock is held.</summary>
    /// <param name="shardIndex">The shard to process.</param>
    /// <param name="predicate">The predicate selecting entries to remove.</param>
    /// <param name="keysBuffer">The reusable pooled key buffer.</param>
    /// <returns>The number of removed entries.</returns>
    private int RemoveManyFromShard(
        int shardIndex,
        Func<KeyValuePair<TKey, TValue>, bool> predicate,
        ref TKey[] keysBuffer)
    {
        Locks[shardIndex].EnterWriteLock();
        try
        {
            var dictionary = Quads[shardIndex];
            var keysCount = CollectMatchingKeys(dictionary, predicate, ref keysBuffer);
            return RemoveCollectedKeys(dictionary, keysBuffer, keysCount);
        }
        finally
        {
            Locks[shardIndex].ExitWriteLock();
        }
    }

    /// <summary>Removes keys previously collected for one shard.</summary>
    /// <param name="dictionary">The dictionary to update.</param>
    /// <param name="keysBuffer">The buffer containing keys.</param>
    /// <param name="keysCount">The number of valid keys in the buffer.</param>
    /// <returns>The number of entries removed.</returns>
    private int RemoveCollectedKeys(QuadDictionary<TKey, TValue> dictionary, TKey[] keysBuffer, int keysCount)
    {
        var hasIndices = !Indices.IsEmpty;
        var removed = 0;
        for (var i = 0; i < keysCount; i++)
        {
            if (!dictionary.Remove(keysBuffer[i], out var value))
            {
                continue;
            }

            if (hasIndices)
            {
                NotifyIndicesRemoved(value);
            }

            removed++;
        }

        return removed;
    }

    /// <summary>
    /// Adds the specified key/value pairs to the collection, distributing them across internal shards for optimized
    /// storage and concurrency.
    /// </summary>
    /// <param name="items">An array of key/value pairs to add to the collection. Each key must be non-null and conform to the requirements
    /// of the underlying dictionary.</param>
    /// <remarks>This method batches additions for efficiency and may perform operations in parallel if the
    /// number of items exceeds a predefined threshold. If a key already exists, its value is overwritten. Index
    /// notifications are triggered for each added value if indices are present.</remarks>
    private void AddRangeCore(KeyValuePair<TKey, TValue>[] items)
    {
        var count = items.Length;
        if (count == 0)
        {
            return;
        }

        var rentedShardIndexes = (int[]?)null;
        var shardIndexes = count <= StackAllocationThreshold
            ? stackalloc int[count]
            : (rentedShardIndexes = ArrayPool<int>.Shared.Rent(count)).AsSpan(0, count);

        try
        {
            Span<int> shardCounts = stackalloc int[ShardCount];
            shardCounts.Clear();
            var itemsSpan = items.AsSpan();
            for (var i = 0; i < count; i++)
            {
                var shardIndex = GetShard(itemsSpan[i].Key);
                shardIndexes[i] = shardIndex;
                shardCounts[shardIndex]++;
            }

            EnterAllWriteLocks();

            try
            {
                EnsureShardCapacities(shardCounts);
                AddToCount(AddPreparedItems(itemsSpan, shardIndexes, !Indices.IsEmpty));
            }
            finally
            {
                ExitAllWriteLocks();
            }
        }
        finally
        {
            if (rentedShardIndexes is not null)
            {
                ArrayPool<int>.Shared.Return(rentedShardIndexes);
            }
        }

        EmitBatchAddedDirect(items, count);
    }

    /// <summary>Adds a collection of key/value pairs to the underlying data structure, distributing them across shards as appropriate.</summary>
    /// <param name="items">The list of key/value pairs to add. Cannot be null. Each key is assigned to a shard based on its value.</param>
    /// <remarks>If the number of items meets or exceeds a parallelization threshold, the addition is
    /// performed in parallel for improved performance. The method acquires write locks on affected shards during the
    /// operation. Indices, if present, are updated for each added value.</remarks>
    private void AddRangeCore(IList<KeyValuePair<TKey, TValue>> items)
    {
        var count = items.Count;
        if (count == 0)
        {
            return;
        }

        var rentedShardIndexes = (int[]?)null;
        var shardIndexes = count <= StackAllocationThreshold
            ? stackalloc int[count]
            : (rentedShardIndexes = ArrayPool<int>.Shared.Rent(count)).AsSpan(0, count);

        try
        {
            Span<int> shardCounts = stackalloc int[ShardCount];
            shardCounts.Clear();
            for (var i = 0; i < count; i++)
            {
                var shardIndex = GetShard(items[i].Key);
                shardIndexes[i] = shardIndex;
                shardCounts[shardIndex]++;
            }

            EnterAllWriteLocks();

            try
            {
                EnsureShardCapacities(shardCounts);
                AddToCount(AddPreparedItems(items, shardIndexes, !Indices.IsEmpty));
            }
            finally
            {
                ExitAllWriteLocks();
            }
        }
        finally
        {
            if (rentedShardIndexes is not null)
            {
                ArrayPool<int>.Shared.Return(rentedShardIndexes);
            }
        }

        EmitBatchAddedFromList(items, count);
    }

    /// <summary>Ensures each shard can accept its prepared additions without resizing.</summary>
    /// <param name="shardCounts">The number of additions prepared for each shard.</param>
    private void EnsureShardCapacities(ReadOnlySpan<int> shardCounts)
    {
        for (var i = 0; i < ShardCount; i++)
        {
            if (shardCounts[i] == 0)
            {
                continue;
            }

            var dictionary = Quads[i];
            dictionary.EnsureCapacity(dictionary.Count + shardCounts[i]);
        }
    }

    /// <summary>Adds prepared array items directly to their shards.</summary>
    /// <param name="items">The items to add.</param>
    /// <param name="shardIndexes">The precomputed shard for each item.</param>
    /// <param name="hasIndices">Whether secondary indices need updates.</param>
    /// <returns>The number of newly added keys.</returns>
    private int AddPreparedItems(
        ReadOnlySpan<KeyValuePair<TKey, TValue>> items,
        ReadOnlySpan<int> shardIndexes,
        bool hasIndices)
    {
        var added = 0;
        for (var i = 0; i < items.Length; i++)
        {
            added += AddOrUpdatePreparedItem(items[i], shardIndexes[i], hasIndices);
        }

        return added;
    }

    /// <summary>Adds prepared list items directly to their shards.</summary>
    /// <param name="items">The items to add.</param>
    /// <param name="shardIndexes">The precomputed shard for each item.</param>
    /// <param name="hasIndices">Whether secondary indices need updates.</param>
    /// <returns>The number of newly added keys.</returns>
    private int AddPreparedItems(
        IList<KeyValuePair<TKey, TValue>> items,
        ReadOnlySpan<int> shardIndexes,
        bool hasIndices)
    {
        var added = 0;
        for (var i = 0; i < shardIndexes.Length; i++)
        {
            added += AddOrUpdatePreparedItem(items[i], shardIndexes[i], hasIndices);
        }

        return added;
    }

    /// <summary>Adds or updates one item after its shard has been selected and locked.</summary>
    /// <param name="item">The key/value pair to store.</param>
    /// <param name="shardIndex">The precomputed shard index.</param>
    /// <param name="hasIndices">Whether secondary indices need updates.</param>
    /// <returns>One for a new key; otherwise, zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AddOrUpdatePreparedItem(KeyValuePair<TKey, TValue> item, int shardIndex, bool hasIndices)
    {
        ref var value = ref Quads[shardIndex].GetValueRefOrAddDefault(item.Key, out var exists);
        if (hasIndices && exists)
        {
            NotifyIndicesRemoved(value!);
        }

        value = item.Value;
        if (hasIndices)
        {
            NotifyIndicesAdded(item.Value);
        }

        return exists ? 0 : 1;
    }

    /// <summary>Acquires every shard write lock in stable order.</summary>
    private void EnterAllWriteLocks()
    {
        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterWriteLock();
        }
    }

    /// <summary>Releases every shard write lock in reverse order.</summary>
    private void ExitAllWriteLocks()
    {
        for (var i = ShardCount - 1; i >= 0; i--)
        {
            Locks[i].ExitWriteLock();
        }
    }

    /// <summary>Removes the specified keys from the underlying data store, updating all relevant shards and indices as necessary.</summary>
    /// <param name="keys">An array of keys to remove from the data store. Cannot be null. If the array is empty, no action is taken.</param>
    /// <remarks>This method distributes key removals across internal shards for efficiency. For large numbers
    /// of keys, removals may be processed in parallel to improve performance. Any associated indices are updated
    /// accordingly when keys are removed.</remarks>
    private void RemoveKeysCore(TKey[] keys)
    {
        var count = keys.Length;
        if (count == 0)
        {
            return;
        }

        var keysSpan = keys.AsSpan();
        var removed = 0;

        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterWriteLock();
        }

        try
        {
            var hasIndices = !Indices.IsEmpty;
            for (var i = 0; i < count; i++)
            {
                var key = keysSpan[i];
                var shardIdx = GetShard(key);
                if (!Quads[shardIdx].Remove(key, out var val))
                {
                    continue;
                }

                removed++;
                if (hasIndices)
                {
                    NotifyIndicesRemoved(val);
                }
            }
        }
        finally
        {
            for (var i = ShardCount - 1; i >= 0; i--)
            {
                Locks[i].ExitWriteLock();
            }
        }

        if (removed <= 0)
        {
            return;
        }

        AddToCount(-removed);
        Emit(CacheAction.BatchOperation, default);
    }

    /// <summary>Removes the specified keys from the underlying data store, updating any associated indices as needed.</summary>
    /// <param name="keys">A list of keys to remove from the data store. Cannot be null. Keys that do not exist are ignored.</param>
    /// <remarks>This method processes removals in parallel if the number of keys meets or exceeds a
    /// predefined threshold for improved performance. Associated indices are updated for each successfully removed key.
    /// The method is not thread-safe and should be called with appropriate synchronization if used in a multithreaded
    /// context.</remarks>
    private void RemoveKeysCore(IList<TKey> keys)
    {
        var count = keys.Count;
        if (count == 0)
        {
            return;
        }

        var removed = 0;

        for (var i = 0; i < ShardCount; i++)
        {
            Locks[i].EnterWriteLock();
        }

        try
        {
            var hasIndices = !Indices.IsEmpty;
            for (var i = 0; i < count; i++)
            {
                var key = keys[i];
                var shardIdx = GetShard(key);
                if (!Quads[shardIdx].Remove(key, out var val))
                {
                    continue;
                }

                removed++;
                if (hasIndices)
                {
                    NotifyIndicesRemoved(val);
                }
            }
        }
        finally
        {
            for (var i = ShardCount - 1; i >= 0; i--)
            {
                Locks[i].ExitWriteLock();
            }
        }

        if (removed <= 0)
        {
            return;
        }

        AddToCount(-removed);
        Emit(CacheAction.BatchOperation, default);
    }

    /// <summary>Gets data for the GetCountUnsafe operation.</summary>
    /// <returns>The current item count without acquiring locks.</returns>
    private int GetCountUnsafe()
    {
        var count = 0;
        for (var i = 0; i < ShardCount; i++)
        {
            count += Quads[i].Count;
        }

        return count;
    }

    /// <summary>Internal wrapper for Edit operations that bypasses locking and notifications.</summary>
    private sealed class QuaternaryDictEditWrapper : IDictionary<TKey, TValue>
    {
        /// <summary>The dictionary whose shards are edited.</summary>
        private readonly QuaternaryDictionary<TKey, TValue> _parent;

        /// <summary>Initializes a new instance of the <see cref="QuaternaryDictEditWrapper"/> class.</summary>
        /// <param name="parent">The parent value.</param>
        internal QuaternaryDictEditWrapper(QuaternaryDictionary<TKey, TValue> parent) => _parent = parent;

        /// <summary>Gets a collection containing all keys in the dictionary.</summary>
        /// <remarks>The returned collection reflects the current set of keys in the dictionary at the
        /// time of the call. The order of the keys in the collection is not guaranteed. Modifications to the dictionary
        /// after retrieving the collection are not reflected in the returned collection.</remarks>
        public ICollection<TKey> Keys
        {
            get
            {
                var result = new List<TKey>(Count);
                for (var i = 0; i < ShardCount; i++)
                {
                    _parent.Quads[i].CopyKeysTo(result);
                }

                return result;
            }
        }

        /// <summary>Gets a collection containing all values in the dictionary.</summary>
        /// <remarks>The order of the values in the returned collection is not guaranteed. The returned
        /// collection is a snapshot and is not updated if the dictionary changes after the property is
        /// accessed.</remarks>
        public ICollection<TValue> Values
        {
            get
            {
                var result = new List<TValue>(Count);
                for (var i = 0; i < ShardCount; i++)
                {
                    _parent.Quads[i].CopyValuesTo(result);
                }

                return result;
            }
        }

        /// <summary>Gets the total number of elements contained in all shards.</summary>
        public int Count
        {
            get
            {
                var count = 0;
                for (var i = 0; i < ShardCount; i++)
                {
                    count += _parent.Quads[i].Count;
                }

                return count;
            }
        }

        /// <summary>Gets a value indicating whether the collection is read-only.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets or sets the value associated with the specified key.</summary>
        /// <param name="key">The key whose value to get or set.</param>
        /// <returns>The value associated with the specified key.</returns>
        /// <remarks>Setting a value for an existing key may trigger index updates. Getting a value for a
        /// key that does not exist will throw a KeyNotFoundException.</remarks>
        public TValue this[TKey key]
        {
            get
            {
                var idx = GetShard(key);
                return _parent.Quads[idx][key];
            }

            set
            {
                var idx = GetShard(key);
                var dict = _parent.Quads[idx];
                if (dict.TryGetValue(key, out var oldVal))
                {
                    _parent.NotifyIndicesRemoved(oldVal);
                }

                dict[key] = value;
                _parent.NotifyIndicesAdded(value);
            }
        }

        /// <summary>Adds the specified key and value to the collection.</summary>
        /// <param name="key">The key associated with the value to add. Cannot be null.</param>
        /// <param name="value">The value to add to the collection.</param>
        public void Add(TKey key, TValue value)
        {
            var idx = GetShard(key);
            _parent.Quads[idx].Add(key, value);
            _parent.NotifyIndicesAdded(value);
        }

        /// <summary>Adds the specified key/value pair to the collection.</summary>
        /// <param name="item">The key/value pair to add to the collection. The key must not already exist in the collection.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

        /// <summary>Determines whether the dictionary contains an element with the specified key.</summary>
        /// <param name="key">The key to locate in the dictionary. Cannot be null.</param>
        /// <returns><see langword="true"/> if the dictionary contains an element with the specified key; otherwise, <see
        /// langword="false"/>.</returns>
        public bool ContainsKey(TKey key)
        {
            var idx = GetShard(key);
            return _parent.Quads[idx].ContainsKey(key);
        }

        /// <summary>Removes the value with the specified key from the collection.</summary>
        /// <param name="key">The key of the element to remove.</param>
        /// <returns>true if the element is successfully found and removed; otherwise, false.</returns>
        public bool Remove(TKey key)
        {
            var idx = GetShard(key);
            if (!_parent.Quads[idx].Remove(key, out var val))
            {
                return false;
            }

            _parent.NotifyIndicesRemoved(val);
            return true;
        }

        /// <summary>Removes the first occurrence of the specified key/value pair from the collection.</summary>
        /// <param name="item">The key/value pair to remove from the collection. The pair is removed only if both the key and value match
        /// an entry in the collection.</param>
        /// <returns>true if the key/value pair was found and removed; otherwise, false.</returns>
        public bool Remove(KeyValuePair<TKey, TValue> item) => Contains(item) && Remove(item.Key);

        /// <summary>Attempts to retrieve the value associated with the specified key.</summary>
        /// <param name="key">The key whose value to retrieve.</param>
        /// <param name="value">When this method returns, contains the value associated with the specified key, if the key is found;
        /// otherwise, the default value for the type of the value parameter. This parameter is passed uninitialized.</param>
        /// <returns>true if the object that implements the method contains an element with the specified key; otherwise, false.</returns>
#if NETFRAMEWORK
        public bool TryGetValue(TKey key, out TValue value)
#else
        public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
#endif
        {
            var idx = GetShard(key);
            var found = _parent.Quads[idx].TryGetValue(key, out var result);
            value = result!;
            return found;
        }

        /// <summary>Removes all items from the collection, resetting it to an empty state.</summary>
        /// <remarks>This method clears all data from the collection, including any associated indices.
        /// After calling this method, the collection will contain no items and all indices will be empty. This
        /// operation is not reversible.</remarks>
        public void Clear()
        {
            for (var i = 0; i < ShardCount; i++)
            {
                _parent.Quads[i].Clear();
            }

            if (_parent.Indices.IsEmpty)
            {
                return;
            }

            foreach (var pair in _parent.Indices)
            {
                pair.Value.Clear();
            }
        }

        /// <summary>Determines whether the dictionary contains the specified key and value pair.</summary>
        /// <param name="item">The key and value pair to locate in the dictionary. The key is used to locate the entry, and the value is
        /// compared to the value associated with the key.</param>
        /// <returns>true if the dictionary contains an element with the specified key and value; otherwise, false.</returns>
        /// <remarks>The value comparison uses the default equality comparer for the value type. If the
        /// key is not found, the method returns false.</remarks>
        public bool Contains(KeyValuePair<TKey, TValue> item) =>
            TryGetValue(item.Key, out var v) && EqualityComparer<TValue>.Default.Equals(v, item.Value);

        /// <summary>Copies the elements of the collection to the specified array, starting at the given array index.</summary>
        /// <param name="array">The one-dimensional array of key/value pairs that is the destination of the elements copied from the
        /// collection. The array must have zero-based indexing.</param>
        /// <param name="arrayIndex">The zero-based index in the destination array at which copying begins.</param>
        /// <remarks>The destination array must be large enough to contain all the elements of the
        /// collection, starting at the specified index. The order of the copied elements matches the enumeration order
        /// of the collection.</remarks>
        public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
        {
            for (var i = 0; i < ShardCount; i++)
            {
                foreach (var kvp in _parent.Quads[i])
                {
                    array[arrayIndex] = kvp;
                    arrayIndex++;
                }
            }
        }

        /// <summary>Returns an enumerator that iterates through the collection of key/value pairs in the dictionary.</summary>
        /// <returns>An enumerator for the collection of key/value pairs contained in the dictionary.</returns>
        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
        {
            for (var i = 0; i < ShardCount; i++)
            {
                foreach (var kvp in _parent.Quads[i])
                {
                    yield return kvp;
                }
            }
        }

        /// <summary>Returns an enumerator that iterates through the collection.</summary>
        /// <returns>An enumerator that can be used to iterate through the collection.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
