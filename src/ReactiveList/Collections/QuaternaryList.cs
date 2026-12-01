// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif
/// <summary>
/// Represents a high-performance, thread-safe list that partitions its elements across four internal shards for
/// efficient concurrent access and batch operations. Supports secondary indexing for fast lookups by custom keys.
/// </summary>
/// <typeparam name="T">The type of elements stored in the list. Must be non-nullable.</typeparam>
/// <remarks>QuaternaryList{T} is optimized for scenarios involving frequent additions, removals, and batch
/// operations on large datasets. Internally, items are distributed across four shards to reduce contention and improve
/// parallelism. The collection is not read-only and supports dynamic growth. Secondary indices can be added to enable
/// efficient lookups by arbitrary keys, which is useful for advanced querying scenarios. All public methods are
/// thread-safe. The list may hold equal items more than once; an index returns one entry per copy. Enumeration, ToArray
/// and Snapshot work on a point-in-time copy, so a consumer can call back into the list while enumerating. Direct
/// index-based operations (such as Insert, RemoveAt, or setting by index) are not supported and
/// will throw exceptions; use Add, Remove, or batch methods instead. The callbacks given to Edit run while every shard
/// is locked and must not call back into the list.</remarks>
[System.Diagnostics.DebuggerDisplay("QuaternaryList: {BaseQuads}")]
[SkipLocalsInit]
public class QuaternaryList<T> : QuaternaryBase<T, T>, IQuaternaryList<T>
    where T : notnull
{
    /// <summary>Initial capacity used for buffers that collect removed items.</summary>
    private const int InitialRemovalBufferSize = 64;

    /// <summary>Multiplier applied when a removal buffer grows.</summary>
    private const int CapacityGrowthFactor = 2;

    /// <summary>Largest buffer allocated on the stack.</summary>
    private const int StackAllocationThreshold = 1024;

    /// <inheritdoc/>
    protected override IReadOnlyList<IQuad<T>> BaseQuads => Quads;

    /// <summary>Gets the typed shard containers used by the list implementation.</summary>
    private QuadList<T>[] Quads { get; } =
    [
        [],
        [],
        [],
        []
    ];

    /// <summary>Gets or sets the element at the specified index.</summary>
    /// <param name="index">The zero-based index of the element.</param>
    /// <returns>The element at the specified index.</returns>
    /// <exception cref="NotSupportedException">Setting an element by index is not supported.</exception>
    public T this[int index]
    {
        get => GetAtGlobalIndex(index);
        set => throw new NotSupportedException("Direct index replacement in sharded list is unstable. Use Remove/Add.");
    }

    /// <summary>Adds the specified item to the collection.</summary>
    /// <param name="item">The item to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item)
    {
        var idx = GetShardIndex(item);
        var shardLock = Locks[idx];
        shardLock.EnterWriteLock();
        try
        {
            ThrowIfDisposed();
            Quads[idx].Add(item);
            AddToCount(1);
            IndexAdded(item);
            PublishLocked(CacheAction.Added, item);
        }
        finally
        {
            shardLock.ExitWriteLock();
        }

        RaisePropertyChanged();
    }

    /// <summary>Removes the specified item from the collection.</summary>
    /// <param name="item">The item to remove.</param>
    /// <returns>true if the item was removed; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(T item)
    {
        var idx = GetShardIndex(item);
        var shardLock = Locks[idx];
        bool removed;
        shardLock.EnterWriteLock();
        try
        {
            ThrowIfDisposed();
            removed = Quads[idx].Remove(item);
            if (removed)
            {
                AddToCount(-1);
                IndexRemoved(item);
                PublishLocked(CacheAction.Removed, item);
            }
        }
        finally
        {
            shardLock.ExitWriteLock();
        }

        if (removed)
        {
            RaisePropertyChanged();
        }

        return removed;
    }

    /// <summary>Adds the elements of the specified collection to the current set.</summary>
    /// <param name="collection">The collection of elements to add.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    public void AddRange(IEnumerable<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        AddFromCollection(collection, replace: false);
    }

    /// <summary>Removes all elements in the specified collection from the current set.</summary>
    /// <param name="collection">The collection of elements to remove.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    /// <remarks>An item that appears n times in <paramref name="collection"/> removes up to n equal copies from the list.</remarks>
    public void RemoveRange(IEnumerable<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        if (collection is T[] array)
        {
            _ = RemoveRangeCore(array);
            return;
        }

#if NET8_0_OR_GREATER
        if (collection is List<T> list)
        {
            _ = RemoveRangeCore(CollectionsMarshal.AsSpan(list));
            return;
        }
#endif

        var items = collection is ICollection<T> sized ? CopyToArray(sized) : [.. collection];
        _ = RemoveRangeCore(items);
    }

    /// <summary>Removes all elements that match the specified predicate from the collection.</summary>
    /// <param name="predicate">A function that returns true for elements that should be removed.</param>
    /// <returns>The number of elements removed from the collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    /// <remarks>The predicate runs on a point-in-time copy outside the locks, so it may read the list. Items added
    /// after the copy was taken are not considered.</remarks>
    public int RemoveMany(Func<T, bool> predicate)
    {
        ArgumentExceptionHelper.ThrowIfNull(predicate);

        var snapshot = RentSnapshot(out var snapshotCount);
        T[]? matches = null;
        var matchCount = 0;
        try
        {
            for (var i = 0; i < snapshotCount; i++)
            {
                if (predicate(snapshot[i]))
                {
                    QuaternaryShardHelpers.AppendPooled(ref matches, ref matchCount, snapshot[i], InitialRemovalBufferSize, CapacityGrowthFactor);
                }
            }

            return matchCount == 0 ? 0 : RemoveRangeCore(matches.AsSpan(0, matchCount));
        }
        finally
        {
            ArrayPool<T>.Shared.Return(snapshot, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
            if (matches is not null)
            {
                ArrayPool<T>.Shared.Return(matches, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
            }
        }
    }

    /// <summary>Performs a batch edit operation on the collection, ensuring only a single change notification is emitted.</summary>
    /// <param name="editAction">An action that receives an editable list interface to perform modifications.</param>
    /// <exception cref="ArgumentNullException"><paramref name="editAction"/> is <see langword="null"/>.</exception>
    /// <remarks>The action runs while every shard is write-locked, so it must not call back into the list. If it throws,
    /// the edits made so far stay applied, the count and indexes are updated, and the notification is still emitted.</remarks>
    public void Edit(Action<ICollection<T>> editAction)
    {
        ArgumentExceptionHelper.ThrowIfNull(editAction);

        var edited = false;
        try
        {
            QuaternaryShardHelpers.EnterAllWriteLocks(Locks);
            try
            {
                ThrowIfDisposed();
                edited = true;
                try
                {
                    editAction(new QuaternaryEditWrapper(this));
                }
                finally
                {
                    SetCount(SumShardCounts());
                    PublishMarkerLocked(CacheAction.BatchOperation);
                }
            }
            finally
            {
                QuaternaryShardHelpers.ExitAllWriteLocks(Locks);
            }
        }
        finally
        {
            if (edited)
            {
                RaisePropertyChanged();
            }
        }
    }

    /// <summary>Replaces all existing items with new items atomically, emitting a single change notification.</summary>
    /// <param name="items">The new items to replace all existing items with. Cannot be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
    /// <remarks>This operation clears all existing items and adds the new items in a single atomic operation.
    /// Only one change notification is emitted for the entire operation. All indices are updated accordingly.</remarks>
    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        AddFromCollection(items, replace: true);
    }

    /// <summary>Adds a secondary index to enable efficient lookups based on a specified key selector.</summary>
    /// <typeparam name="TKey">The type of the key used for indexing.</typeparam>
    /// <param name="name">The unique name of the index to add.</param>
    /// <param name="keySelector">A function that extracts the key from each item for indexing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <remarks>The index is built and registered while every shard is write-locked, so no item is missed. An existing
    /// index with the same name is replaced.</remarks>
    public void AddIndex<TKey>(string name, Func<T, TKey> keySelector)
        where TKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(name);
        ArgumentExceptionHelper.ThrowIfNull(keySelector);

        var index = new SecondaryIndex<T, TKey>(keySelector);
        QuaternaryShardHelpers.EnterAllWriteLocks(Locks);
        try
        {
            ThrowIfDisposed();
            for (var i = 0; i < FixedShardCount; i++)
            {
                var span = Quads[i].AsSpan();
                for (var j = 0; j < span.Length; j++)
                {
                    index.OnAdded(span[j]);
                }
            }

            RegisterIndex(name, index);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(Locks);
        }
    }

    /// <summary>Retrieves all entities of type T that match the specified key in the given secondary index.</summary>
    /// <typeparam name="TKey">The type of the key used to query the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to query.</param>
    /// <param name="key">The key value to search for within the specified index.</param>
    /// <returns>An enumerable collection of entities that match the specified key, one entry per stored copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="indexName"/> is <see langword="null"/>.</exception>
    public IEnumerable<T> GetItemsBySecondaryIndex<TKey>(string indexName, TKey key)
        where TKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        ThrowIfDisposed();

        return Indices.TryGetValue(indexName, out var idx) && idx is SecondaryIndex<T, TKey> typedIdx ? typedIdx.Lookup(key) : [];
    }

    /// <summary>Determines whether the specified item matches the given key in the specified secondary index.</summary>
    /// <typeparam name="TKey">The type of the key used in the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to use for matching.</param>
    /// <param name="item">The item to check.</param>
    /// <param name="key">The key value to match against.</param>
    /// <returns><see langword="true"/> if the item's indexed value matches the specified key; otherwise, <see langword="false"/>.</returns>
    public bool ItemMatchesSecondaryIndex<TKey>(string indexName, T item, TKey key)
        where TKey : notnull =>
        Indices.TryGetValue(indexName, out var idx)
        && (idx is SecondaryIndex<T, TKey> typedIdx ? typedIdx.MatchesTypedKey(item, key) : idx.MatchesKey(item, key));

    /// <summary>Determines whether the collection contains a specific value.</summary>
    /// <param name="item">The value to locate.</param>
    /// <returns>true if the item is found; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item)
    {
        var idx = GetShardIndex(item);
        var shardLock = Locks[idx];
        shardLock.EnterReadLock();
        try
        {
            ThrowIfDisposed();
            return Quads[idx].Contains(item);
        }
        finally
        {
            shardLock.ExitReadLock();
        }
    }

    /// <summary>Copies the elements of the collection to an array.</summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The index at which to start copying.</param>
    /// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="arrayIndex"/> is negative.</exception>
    /// <exception cref="ArgumentException">The destination does not have room for every element.</exception>
    public void CopyTo(T[] array, int arrayIndex)
    {
        ArgumentExceptionHelper.ThrowIfNull(array);
        QuaternaryShardHelpers.ThrowIfNegative(arrayIndex, nameof(arrayIndex));

        QuaternaryShardHelpers.EnterAllReadLocks(Locks);
        try
        {
            ThrowIfDisposed();
            if (array.Length - arrayIndex < SumShardCounts())
            {
                throw new ArgumentException("The destination array is too small.", nameof(array));
            }

            for (var i = 0; i < FixedShardCount; i++)
            {
                Quads[i].CopyTo(array, arrayIndex);
                arrayIndex += Quads[i].Count;
            }
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(Locks);
        }
    }

    /// <summary>Returns an enumerator over a point-in-time copy of the collection.</summary>
    /// <returns>An enumerator for the collection.</returns>
    /// <remarks>No lock is held while the enumerator is in use. Dispose the enumerator to return its buffer to the pool.</remarks>
    public override IEnumerator<T> GetEnumerator()
    {
        var snapshot = RentSnapshot(out var count);
        return new PooledSnapshotEnumerator<T>(snapshot, count);
    }

    /// <summary>Creates a snapshot of the current items as a read-only list.</summary>
    /// <returns>A read-only list containing the items at the time of the call. The returned list is independent of subsequent
    /// changes to the original collection.</returns>
    public IReadOnlyList<T> Snapshot()
    {
        ThrowIfDisposed();
        return Count == 0 ? [] : CopyToArray();
    }

    /// <inheritdoc/>
    internal override T[] CopyToArray()
    {
        QuaternaryShardHelpers.EnterAllReadLocks(Locks);
        try
        {
            ThrowIfDisposed();
            var total = SumShardCounts();
            if (total == 0)
            {
                return [];
            }

            var result = new T[total];
            var offset = 0;
            for (var i = 0; i < FixedShardCount; i++)
            {
                Quads[i].CopyTo(result, offset);
                offset += Quads[i].Count;
            }

            return result;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(Locks);
        }
    }

    /// <summary>Counts how often each item occurs, per shard.</summary>
    /// <param name="shardIndex">The shard the item belongs to.</param>
    /// <param name="item">The item to count.</param>
    /// <param name="counts">The per-shard count dictionaries, created on demand.</param>
    /// <param name="capacity">The capacity for a dictionary created by this call.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddRemoveCount(int shardIndex, T item, Dictionary<T, int>?[] counts, int capacity)
    {
        var shardCounts = counts[shardIndex] ??= [with(capacity)];
        shardCounts[item] = shardCounts.TryGetValue(item, out var existing) ? existing + 1 : 1;
    }

    /// <summary>Calculates the shard index for the specified item based on its hash code.</summary>
    /// <param name="item">The item for which to compute the shard index. Can be null.</param>
    /// <returns>An integer representing the zero-based index of the shard to which the item is assigned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetShardIndex(T? item) => ShardHash.GetShardIndex4(item);

    /// <summary>Copies the items of a sized collection into a new array.</summary>
    /// <param name="collection">The collection to copy.</param>
    /// <returns>An array holding the items.</returns>
    private static T[] CopyToArray(ICollection<T> collection)
    {
        var copy = new T[collection.Count];
        collection.CopyTo(copy, 0);
        return copy;
    }

    /// <summary>Retrieves the element at the specified global index across all shards.</summary>
    /// <param name="index">The zero-based global index of the element to retrieve. Must be greater than or equal to 0 and less than the
    /// total number of elements.</param>
    /// <returns>The element of type T located at the specified global index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the specified index is less than 0 or greater than or equal to the total number of elements.</exception>
    private T GetAtGlobalIndex(int index)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(Locks);
        try
        {
            ThrowIfDisposed();
            if ((uint)index >= (uint)SumShardCounts())
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            for (var i = 0; i < FixedShardCount; i++)
            {
                var quadCount = Quads[i].Count;
                if (index < quadCount)
                {
                    return Quads[i][index];
                }

                index -= quadCount;
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(Locks);
        }
    }

    /// <summary>Copies every item into a rented array while holding all shard read locks.</summary>
    /// <param name="count">Receives the number of items copied.</param>
    /// <returns>A rented array the caller must return to the shared pool.</returns>
    private T[] RentSnapshot(out int count)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(Locks);
        try
        {
            ThrowIfDisposed();
            count = SumShardCounts();
            var buffer = ArrayPool<T>.Shared.Rent(count);
            var offset = 0;
            for (var i = 0; i < FixedShardCount; i++)
            {
                Quads[i].CopyTo(buffer, offset);
                offset += Quads[i].Count;
            }

            return buffer;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(Locks);
        }
    }

    /// <summary>Adds or replaces the contents from any collection shape without copying when the shape allows it.</summary>
    /// <param name="collection">The items.</param>
    /// <param name="replace">Whether the existing items are removed first.</param>
    private void AddFromCollection(IEnumerable<T> collection, bool replace)
    {
        if (collection is T[] array)
        {
            AddCore(array, replace);
            return;
        }

#if NET8_0_OR_GREATER
        if (collection is List<T> list)
        {
            AddCore(CollectionsMarshal.AsSpan(list), replace);
            return;
        }
#endif

        AddCore(collection is ICollection<T> sized ? CopyToArray(sized) : [.. collection], replace);
    }

    /// <summary>Adds the items to the shards, optionally replacing the current contents, and publishes one notification.</summary>
    /// <param name="items">The items to add.</param>
    /// <param name="replace">Whether the existing items are removed first.</param>
    private void AddCore(ReadOnlySpan<T> items, bool replace)
    {
        var count = items.Length;
        if (count == 0 && !replace)
        {
            return;
        }

        var rentedShardIndexes = (int[]?)null;
        var shardIndexes = count <= StackAllocationThreshold
            ? stackalloc int[count]
            : (rentedShardIndexes = ArrayPool<int>.Shared.Rent(count)).AsSpan(0, count);

        try
        {
            Span<int> shardCounts = stackalloc int[FixedShardCount];
            _ = QuaternaryShardHelpers.PartitionSpan(items, shardIndexes, shardCounts, GetShardIndex);

            QuaternaryShardHelpers.EnterAllWriteLocks(Locks);
            try
            {
                ThrowIfDisposed();
                if (replace)
                {
                    ClearShards();
                }

                EnsureShardCapacities(shardCounts);
                for (var i = 0; i < count; i++)
                {
                    Quads[shardIndexes[i]].AddAssumeCapacity(items[i]);
                    IndexAdded(items[i]);
                }

                AddToCount(count);
                if (replace)
                {
                    PublishMarkerLocked(CacheAction.BatchOperation);
                }
                else
                {
                    PublishBatchLocked(CacheAction.BatchAdded, items);
                }
            }
            finally
            {
                QuaternaryShardHelpers.ExitAllWriteLocks(Locks);
            }
        }
        finally
        {
            if (rentedShardIndexes is not null)
            {
                ArrayPool<int>.Shared.Return(rentedShardIndexes);
            }
        }

        RaisePropertyChanged();
    }

    /// <summary>Clears every shard, the count, and the indexes while all shard locks are held.</summary>
    private void ClearShards()
    {
        for (var i = 0; i < FixedShardCount; i++)
        {
            Quads[i].Clear();
        }

        SetCount(0);
        ClearIndices();
    }

    /// <summary>Ensures each shard can accept its prepared additions without resizing.</summary>
    /// <param name="shardCounts">The number of additions prepared for each shard.</param>
    private void EnsureShardCapacities(ReadOnlySpan<int> shardCounts)
    {
        for (var i = 0; i < FixedShardCount; i++)
        {
            if (shardCounts[i] == 0)
            {
                continue;
            }

            var quad = Quads[i];
            quad.EnsureCapacity(quad.Count + shardCounts[i]);
        }
    }

    /// <summary>Removes the specified items from the collection, one shard at a time.</summary>
    /// <param name="items">The items to remove; an item listed n times removes up to n copies.</param>
    /// <returns>The number of items removed.</returns>
    private int RemoveRangeCore(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return 0;
        }

        // Sizing each per-shard dictionary up front avoids the intermediate arrays a growing dictionary allocates.
        Span<int> shardTotals = stackalloc int[FixedShardCount];
        shardTotals.Clear();
        for (var i = 0; i < items.Length; i++)
        {
            shardTotals[GetShardIndex(items[i])]++;
        }

        var counts = new Dictionary<T, int>?[FixedShardCount];
        for (var i = 0; i < items.Length; i++)
        {
            var shard = GetShardIndex(items[i]);
            AddRemoveCount(shard, items[i], counts, shardTotals[shard]);
        }

        int removed;
        QuaternaryShardHelpers.EnterAllWriteLocks(Locks);
        try
        {
            ThrowIfDisposed();
            removed = RemoveCountedItemsLocked(counts, items.Length);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(Locks);
        }

        if (removed > 0)
        {
            RaisePropertyChanged();
        }

        return removed;
    }

    /// <summary>Removes the counted items from every shard and publishes one notification; the caller holds all write locks.</summary>
    /// <param name="counts">How many copies of each item to remove, per shard.</param>
    /// <param name="requested">The total number of copies requested.</param>
    /// <returns>The number of items removed.</returns>
    private int RemoveCountedItemsLocked(Dictionary<T, int>?[] counts, int requested)
    {
        var observed = HasChangeObservers();
        var limit = Math.Min(requested, SumShardCounts());
        var buffer = RentRemovalBuffer(observed, limit);
        try
        {
            var removed = 0;
            for (var shard = 0; shard < FixedShardCount; shard++)
            {
                removed += RemoveCountedFromShard(shard, counts[shard], buffer, removed);
            }

            if (removed > 0)
            {
                AddToCount(-removed);
                IndexRemovedItems(buffer, removed);
                PublishRemoved(observed ? buffer : null, removed);
            }

            return removed;
        }
        finally
        {
            if (buffer is not null && !observed)
            {
                ArrayPool<T>.Shared.Return(buffer, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
            }
        }
    }

    /// <summary>Gets the buffer that collects removed items, or <see langword="null"/> when nobody needs them.</summary>
    /// <param name="observed">Whether a subscriber needs the removed items.</param>
    /// <param name="limit">The largest number of items that can be removed.</param>
    /// <returns>A plain array for subscribers (published batches are never pooled), a rented array for indexes only, or <see langword="null"/>.</returns>
    private T[]? RentRemovalBuffer(bool observed, int limit)
    {
        if (observed)
        {
            return new T[limit];
        }

        return HasIndices ? ArrayPool<T>.Shared.Rent(limit) : null;
    }

    /// <summary>Removes the counted copies from one shard.</summary>
    /// <param name="shard">The shard to process.</param>
    /// <param name="shardCounts">The copies to remove from this shard, or <see langword="null"/> when none.</param>
    /// <param name="buffer">The buffer receiving removed items, or <see langword="null"/>.</param>
    /// <param name="offset">The buffer position at which this shard starts writing.</param>
    /// <returns>The number of items removed from the shard.</returns>
    private int RemoveCountedFromShard(int shard, Dictionary<T, int>? shardCounts, T[]? buffer, int offset) =>
        shardCounts is null ? 0 : Quads[shard].RemoveMatching(shardCounts, buffer is null ? default : buffer.AsSpan(offset));

    /// <summary>Notifies the indexes of every removed item.</summary>
    /// <param name="buffer">The buffer holding the removed items, or <see langword="null"/>.</param>
    /// <param name="removed">The number of removed items.</param>
    private void IndexRemovedItems(T[]? buffer, int removed)
    {
        if (buffer is null || !HasIndices)
        {
            return;
        }

        for (var i = 0; i < removed; i++)
        {
            IndexRemoved(buffer[i]);
        }
    }

    /// <summary>Publishes a removal batch when the buffer is publishable; otherwise only advances the version.</summary>
    /// <param name="publishable">A plain array holding the removed items, or <see langword="null"/> when nobody is listening.</param>
    /// <param name="removed">The number of removed items.</param>
    private void PublishRemoved(T[]? publishable, int removed)
    {
        if (publishable is null)
        {
            AdvanceVersion();
            return;
        }

        PublishOwnedBatchLocked(CacheAction.BatchRemoved, publishable, removed);
    }

    /// <summary>Internal wrapper for Edit operations that bypasses locking and notifications.</summary>
    private sealed class QuaternaryEditWrapper : ICollection<T>
    {
        /// <summary>The list whose shards are edited.</summary>
        private readonly QuaternaryList<T> _parent;

        /// <summary>Initializes a new instance of the <see cref="QuaternaryEditWrapper"/> class.</summary>
        /// <param name="parent">The list being edited.</param>
        internal QuaternaryEditWrapper(QuaternaryList<T> parent) => _parent = parent;

        /// <summary>Gets the total number of items contained in all shards.</summary>
        public int Count => _parent.SumShardCounts();

        /// <summary>Gets a value indicating whether the collection is read-only.</summary>
        public bool IsReadOnly => false;

        /// <summary>Adds the specified item to the collection.</summary>
        /// <param name="item">The item to add to the collection.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(T item)
        {
            _parent.Quads[GetShardIndex(item)].Add(item);
            _parent.IndexAdded(item);
        }

        /// <summary>Removes the specified item from the collection.</summary>
        /// <param name="item">The item to remove from the collection.</param>
        /// <returns>true if the item was successfully removed; otherwise, false.</returns>
        public bool Remove(T item)
        {
            if (!_parent.Quads[GetShardIndex(item)].Remove(item))
            {
                return false;
            }

            _parent.IndexRemoved(item);
            return true;
        }

        /// <summary>Removes all items from the collection, including all shards and associated indices.</summary>
        public void Clear()
        {
            for (var i = 0; i < FixedShardCount; i++)
            {
                _parent.Quads[i].Clear();
            }

            _parent.ClearIndices();
        }

        /// <summary>Determines whether the collection contains a specific value.</summary>
        /// <param name="item">The value to locate in the collection.</param>
        /// <returns>true if the item is found in the collection; otherwise, false.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Contains(T item) => _parent.Quads[GetShardIndex(item)].Contains(item);

        /// <summary>Copies the elements of the collection to the specified array, starting at the specified array index.</summary>
        /// <param name="array">The one-dimensional array that is the destination of the elements copied from the collection.</param>
        /// <param name="arrayIndex">The zero-based index in the destination array at which copying begins.</param>
        public void CopyTo(T[] array, int arrayIndex)
        {
            for (var i = 0; i < FixedShardCount; i++)
            {
                var quad = _parent.Quads[i];
                quad.CopyTo(array, arrayIndex);
                arrayIndex += quad.Count;
            }
        }

        /// <summary>Returns an enumerator over a copy of the items contained in all shards.</summary>
        /// <returns>An enumerator that can be used to iterate through the items in the collection.</returns>
        public IEnumerator<T> GetEnumerator()
        {
            var copy = new T[Count];
            CopyTo(copy, 0);
            return ((IEnumerable<T>)copy).GetEnumerator();
        }

        /// <summary>Returns an enumerator that iterates through the collection.</summary>
        /// <returns>An <see cref="IEnumerator"/> object that can be used to iterate through the collection.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
