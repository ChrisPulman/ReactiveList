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
/// operations on large datasets. Internally, items are distributed across four shards, each guarded by its own reader-writer
/// lock, to reduce contention and improve parallelism. Operations that touch several shards take the locks in ascending shard
/// order. Change notifications are queued while the shard lock is still held, so observers see changes in the order they
/// happened, and are delivered by a single background reader. After <see cref="Dispose"/> every operation that reads or writes
/// items throws <see cref="ObjectDisposedException"/>. The collection is not read-only and supports dynamic growth. Secondary
/// indices can be added to enable efficient lookups by arbitrary keys. All public methods are thread-safe. The list may hold
/// equal items more than once; an index returns one entry per copy. Enumeration, ToArray and Snapshot work on a point-in-time
/// copy, so a consumer can call back into the list while enumerating. Direct index-based operations (such as Insert, RemoveAt,
/// or setting by index) are not supported and will throw exceptions; use Add, Remove, or batch methods instead. The callbacks
/// given to Edit run while every shard is locked and must not call back into the list.</remarks>
[System.Diagnostics.DebuggerDisplay("QuaternaryList: {Count}")]
[SkipLocalsInit]
public sealed class QuaternaryList<T> : IQuaternaryList<T>, IVersionedSnapshotSource<T>, INotifyPropertyChanged, IReactiveSourceWithOptions
    where T : notnull
{
    /// <summary>Initial capacity used for buffers that collect removed items.</summary>
    private const int InitialRemovalBufferSize = 64;

    /// <summary>Multiplier applied when a removal buffer grows.</summary>
    private const int CapacityGrowthFactor = 2;

    /// <summary>Largest buffer allocated on the stack.</summary>
    private const int StackAllocationThreshold = 1024;

    /// <summary>The first shard, held in its own field so <see cref="Count"/> needs no array access.</summary>
    private readonly QuadList<T> _first;

    /// <summary>The second shard.</summary>
    private readonly QuadList<T> _second;

    /// <summary>The third shard.</summary>
    private readonly QuadList<T> _third;

    /// <summary>The fourth shard.</summary>
    private readonly QuadList<T> _fourth;

    /// <summary>The typed shard containers.</summary>
    private readonly QuadList<T>[] _quads;

    /// <summary>The shared collection state.</summary>
    private readonly QuaternaryState<T, T> _state;

    /// <summary>The shard locks, cached from the state to save an indirection on hot paths.</summary>
    private readonly ReaderWriterLockSlim[] _locks;

    /// <summary>Initializes a new instance of the <see cref="QuaternaryList{T}"/> class.</summary>
    /// <remarks>This constructor captures the current synchronization context, which is typically associated
    /// with the UI thread in WPF or Windows Forms applications. Legacy collection-changed handlers are raised on it.</remarks>
    public QuaternaryList()
    {
        _first = [];
        _second = [];
        _third = [];
        _fourth = [];
        _quads = [_first, _second, _third, _fourth];
        _state = QuaternaryCore.CreateState<T, T>([_first, _second, _third, _fourth], nameof(QuaternaryList<>));
        _locks = _state.Locks;
    }

    /// <summary>Occurs when the collection changes.</summary>
    /// <remarks>An exception thrown by a handler is isolated: later notifications are still delivered.</remarks>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => QuaternaryEvents.AddCollectionChangedHandler(_state, this, value);

        remove => QuaternaryEvents.RemoveCollectionChangedHandler(_state, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the total number of items contained in all shards.</summary>
    /// <remarks>Each shard keeps its own count, so the value is exact only while no writer is running.</remarks>
    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _first.VolatileCount + _second.VolatileCount + _third.VolatileCount + _fourth.VolatileCount;
    }

    /// <summary>Gets a value indicating whether the collection is read-only.</summary>
    public bool IsReadOnly => false;

    /// <summary>Gets an observable sequence that emits cache change notifications as they occur.</summary>
    /// <remarks>
    /// This is the primary observable for change notifications. It provides all change information
    /// including single item changes and batch operations. An observer that throws from <c>OnNext</c> is unsubscribed and
    /// receives the exception through its own <c>OnError</c>; other observers are unaffected. Subscribing to a disposed
    /// collection completes immediately, and disposing the collection completes the stream after queued notifications are delivered.
    /// </remarks>
    public IObservable<CacheNotify<T>> Stream => QuaternaryEvents.GetStream(_state);

    /// <inheritdoc/>
    public IObservable<VersionedNotification<T>> VersionedStream => QuaternaryEvents.GetVersionedStream(_state);

    /// <inheritdoc/>
    public ReactiveSourceOptions Options { get; init; } = ReactiveSourceOptions.Default;

    /// <summary>Gets a value indicating whether the object has been disposed.</summary>
    public bool IsDisposed
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _state.Disposed) != 0;
    }

    /// <summary>Gets the current version number of the collection, which is incremented on each modification.</summary>
    /// <remarks>This property can be used for efficient change detection without acquiring locks. Changes made while
    /// nobody observes the collection are counted per shard, so the value only ever grows and changes with every modification.</remarks>
    public long Version => QuaternaryCore.Version(_state);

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
        var shardLock = _locks[idx];
        bool notify;
        Exception? failure;
        shardLock.EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            _quads[idx].Add(item);

            // A throwing key selector must not stop the change from being committed and announced.
            failure = QuaternaryCore.IndexAdded(_state, item);
            QuaternaryCore.PublishLocked(_state, idx, CacheAction.Added, item);
            notify = _state.DeferralDepth == 0;
        }
        finally
        {
            shardLock.ExitWriteLock();
        }

        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        QuaternaryCore.RethrowIfFailed(failure);
    }

    /// <summary>Removes the specified item from the collection.</summary>
    /// <param name="item">The item to remove.</param>
    /// <returns>true if the item was removed; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(T item)
    {
        var idx = GetShardIndex(item);
        var shardLock = _locks[idx];
        bool removed;
        var notify = false;
        Exception? failure = null;
        shardLock.EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            removed = _quads[idx].Remove(item);
            if (removed)
            {
                failure = QuaternaryCore.IndexRemoved(_state, item);
                QuaternaryCore.PublishLocked(_state, idx, CacheAction.Removed, item);
                notify = _state.DeferralDepth == 0;
            }
        }
        finally
        {
            shardLock.ExitWriteLock();
        }

        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        QuaternaryCore.RethrowIfFailed(failure);

        return removed;
    }

    /// <summary>Removes all items from the cache.</summary>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    public void Clear()
    {
        var notify = QuaternaryCore.Clear(_state);
        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
    }

    /// <summary>Defers change notifications until the last active deferral is disposed.</summary>
    /// <returns>The token that releases this deferral.</returns>
    /// <exception cref="ObjectDisposedException">The list is disposed.</exception>
    /// <remarks>Writes are immediately visible to readers. If the list changed, it publishes one reset when notifications resume.
    /// Open and release deferrals outside callbacks that run under a shard lock.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public NotificationDeferral DeferNotifications() => QuaternaryDeferrals.Begin(_state, ResumeNotifications);

    /// <summary>Releases all resources used by the current instance.</summary>
    /// <remarks>Disposal is idempotent and safe to call from several threads. The shards are released under their write locks,
    /// so an operation already running finishes first and later operations throw <see cref="ObjectDisposedException"/>.
    /// The notification stream completes after the notifications already queued are delivered.</remarks>
    public void Dispose() => _ = QuaternaryCore.Dispose(_state);

    /// <summary>Adds the elements of the specified collection to the current set.</summary>
    /// <param name="collection">The collection of elements to add.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    public void AddRange(IEnumerable<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        // Adding nothing must not pay for the batch machinery's stack frame.
        var items = ListCompat.AsSpanOrCopy(collection);
        if (items.IsEmpty)
        {
            return;
        }

        AddCore(items, replace: false);
    }

    /// <summary>Removes all elements in the specified collection from the current set.</summary>
    /// <param name="collection">The collection of elements to remove.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    /// <remarks>An item that appears n times in <paramref name="collection"/> removes up to n equal copies from the list.</remarks>
    public void RemoveRange(IEnumerable<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        _ = RemoveRangeCore(ListCompat.AsSpanOrCopy(collection));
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

        var notify = false;
        try
        {
            QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
            try
            {
                QuaternaryCore.ThrowIfDisposed(_state);
                notify = _state.DeferralDepth == 0;
                try
                {
                    editAction(new QuaternaryEditWrapper(this));
                }
                finally
                {
                    QuaternaryCore.PublishMarkerLocked(_state, CacheAction.BatchOperation);
                }
            }
            finally
            {
                QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
            }
        }
        finally
        {
            QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        }
    }

    /// <summary>Replaces all existing items with new items atomically, emitting a single change notification.</summary>
    /// <param name="collection">The new items to replace all existing items with. Cannot be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    /// <remarks>This operation clears all existing items and adds the new items in a single atomic operation.
    /// Only one change notification is emitted for the entire operation. All indices are updated accordingly.</remarks>
    public void ReplaceAll(IEnumerable<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        AddCore(ListCompat.AsSpanOrCopy(collection), replace: true);
    }

    /// <summary>Adds a secondary index to enable efficient lookups based on a specified key selector.</summary>
    /// <typeparam name="TIndexKey">The type of the key used for indexing.</typeparam>
    /// <param name="indexName">The unique name of the index to add.</param>
    /// <param name="keySelector">A function that extracts the key from each item for indexing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="indexName"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <remarks>The index is built and registered while every shard is write-locked, so no item is missed. An existing
    /// index with the same name is replaced. If <paramref name="keySelector"/> throws while the index is built, the index is not registered.
    /// If it throws later, during a mutation, the mutation is still committed and announced, the index does not hold that item,
    /// and the exception propagates to the caller after the change is complete.</remarks>
    public void AddIndex<TIndexKey>(string indexName, Func<T, TIndexKey> keySelector)
        where TIndexKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        ArgumentExceptionHelper.ThrowIfNull(keySelector);

        var index = new SecondaryIndex<T, TIndexKey>(keySelector);
        QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                var span = _quads[i].AsSpan();
                for (var j = 0; j < span.Length; j++)
                {
                    index.OnAdded(span[j]);
                }
            }

            QuaternaryCore.RegisterIndex(_state, indexName, index);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
        }
    }

    /// <summary>Retrieves all entities of type T that match the specified key in the given secondary index.</summary>
    /// <typeparam name="TIndexKey">The type of the key used to query the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to query.</param>
    /// <param name="key">The key value to search for within the specified index.</param>
    /// <returns>An enumerable collection of entities that match the specified key, one entry per stored copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="indexName"/> is <see langword="null"/>.</exception>
    public IEnumerable<T> GetItemsBySecondaryIndex<TIndexKey>(string indexName, TIndexKey key)
        where TIndexKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        QuaternaryCore.ThrowIfDisposed(_state);

        return QuaternaryCore.TryGetIndex(_state, indexName, out var idx) && idx is SecondaryIndex<T, TIndexKey> typedIdx ? typedIdx.Lookup(key) : [];
    }

    /// <summary>Determines whether the specified item matches the given key in the specified secondary index.</summary>
    /// <typeparam name="TIndexKey">The type of the key used in the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to use for matching.</param>
    /// <param name="item">The item to check.</param>
    /// <param name="key">The key value to match against.</param>
    /// <returns><see langword="true"/> if the item's indexed value matches the specified key; otherwise, <see langword="false"/>.</returns>
    public bool ItemMatchesSecondaryIndex<TIndexKey>(string indexName, T item, TIndexKey key)
        where TIndexKey : notnull =>
        QuaternaryCore.TryGetIndex(_state, indexName, out var idx)
        && (idx is SecondaryIndex<T, TIndexKey> typedIdx ? typedIdx.MatchesTypedKey(item, key) : idx.MatchesKey(item, key));

    /// <summary>Determines whether the collection contains a specific value.</summary>
    /// <param name="item">The value to locate.</param>
    /// <returns>true if the item is found; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item)
    {
        var idx = GetShardIndex(item);
        var shardLock = _locks[idx];
        shardLock.EnterReadLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            return _quads[idx].Contains(item);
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
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(arrayIndex);

        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            if (array.Length - arrayIndex < QuaternaryCore.SumShardCounts(_state))
            {
                throw new ArgumentException("The destination array is too small.", nameof(array));
            }

            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                _quads[i].CopyTo(array, arrayIndex);
                arrayIndex += _quads[i].Count;
            }
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Returns an array containing all elements in the collection.</summary>
    /// <returns>An array that contains all elements of the collection. The array is empty if the collection contains no elements.</returns>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    public T[] ToArray()
    {
        QuaternaryCore.ThrowIfDisposed(_state);
        return Count == 0 ? [] : CopyVersioned(out _);
    }

    /// <inheritdoc/>
    public T[] CopyVersioned(out long version)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            version = Interlocked.Read(ref _state.Version);
            return CopyLocked();
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Returns an enumerator over a point-in-time copy of the collection.</summary>
    /// <returns>An enumerator for the collection.</returns>
    /// <remarks>No lock is held while the enumerator is in use. Dispose the enumerator to return its buffer to the pool.</remarks>
    public IEnumerator<T> GetEnumerator()
    {
        var snapshot = RentSnapshot(out var count);
        return new PooledSnapshotEnumerator<T>(snapshot, count);
    }

    /// <summary>Creates a snapshot of the current items as a read-only list.</summary>
    /// <returns>A read-only list containing the items at the time of the call. The returned list is independent of subsequent
    /// changes to the original collection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<T> Snapshot() => ToArray();

    /// <summary>Returns an enumerator that iterates through the collection.</summary>
    /// <returns>An <see cref="IEnumerator"/> object that can be used to iterate through the collection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Counts how often each item occurs, per shard.</summary>
    /// <param name="shardIndex">The shard the item belongs to.</param>
    /// <param name="item">The item to count.</param>
    /// <param name="counts">The per-shard count dictionaries, created on demand.</param>
    /// <param name="capacity">The capacity for a dictionary created by this call.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddRemoveCount(int shardIndex, T item, Dictionary<T, int>?[] counts, int capacity)
    {
        var shardCounts = counts[shardIndex] ??= [with(capacity)];
        DictionaryCompat.Increment(shardCounts, item);
    }

    /// <summary>Calculates the shard index for the specified item based on its hash code.</summary>
    /// <param name="item">The item for which to compute the shard index. Can be null.</param>
    /// <returns>An integer representing the zero-based index of the shard to which the item is assigned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetShardIndex(T? item) => ShardHash.GetShardIndex4(item);

    /// <summary>Copies the list while all shard locks are held.</summary>
    /// <returns>The contents in shard order.</returns>
    private T[] CopyLocked()
    {
        var total = QuaternaryCore.SumShardCounts(_state);
        if (total == 0)
        {
            return [];
        }

        var result = new T[total];
        var offset = 0;
        for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
        {
            _quads[i].CopyTo(result, offset);
            offset += _quads[i].Count;
        }

        return result;
    }

    /// <summary>Releases the token and reports any deferred property changes outside the shard locks.</summary>
    /// <param name="release">The shared token state.</param>
    private void ResumeNotifications(NotificationDeferralState release)
    {
        var notify = QuaternaryDeferrals.End(_state, release, CopyLocked);
        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
    }

    /// <summary>Retrieves the element at the specified global index across all shards.</summary>
    /// <param name="index">The zero-based global index of the element to retrieve. Must be greater than or equal to 0 and less than the
    /// total number of elements.</param>
    /// <returns>The element of type T located at the specified global index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the specified index is less than 0 or greater than or equal to the total number of elements.</exception>
    private T GetAtGlobalIndex(int index)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            if ((uint)index >= (uint)QuaternaryCore.SumShardCounts(_state))
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                var quadCount = _quads[i].Count;
                if (index < quadCount)
                {
                    return _quads[i][index];
                }

                index -= quadCount;
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Copies every item into a rented array while holding all shard read locks.</summary>
    /// <param name="count">Receives the number of items copied.</param>
    /// <returns>A rented array the caller must return to the shared pool.</returns>
    private T[] RentSnapshot(out int count)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            count = QuaternaryCore.SumShardCounts(_state);
            var buffer = ArrayPool<T>.Shared.Rent(count);
            var offset = 0;
            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                _quads[i].CopyTo(buffer, offset);
                offset += _quads[i].Count;
            }

            return buffer;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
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

        bool notify;
        Exception? failure = null;
        var rentedShardIndexes = (int[]?)null;
        var shardIndexes = count <= StackAllocationThreshold
            ? stackalloc int[count]
            : (rentedShardIndexes = ArrayPool<int>.Shared.Rent(count)).AsSpan(0, count);

        try
        {
            Span<int> shardCounts = stackalloc int[QuaternaryCore.FixedShardCount];
            _ = QuaternaryShardHelpers.PartitionSpan(items, shardIndexes, shardCounts, GetShardIndex);

            QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
            try
            {
                QuaternaryCore.ThrowIfDisposed(_state);
                if (replace)
                {
                    ClearShards();
                }

                EnsureShardCapacities(shardCounts);
                for (var i = 0; i < count; i++)
                {
                    _quads[shardIndexes[i]].AddAssumeCapacity(items[i]);

                    // A throwing key selector must not leave the rest of the batch unstored or the change unannounced.
                    var indexFailure = QuaternaryCore.IndexAdded(_state, items[i]);
                    failure ??= indexFailure;
                }

                if (replace)
                {
                    QuaternaryCore.PublishMarkerLocked(_state, CacheAction.BatchOperation);
                }
                else
                {
                    QuaternaryCore.PublishBatchLocked(_state, 0, CacheAction.BatchAdded, items);
                }

                notify = _state.DeferralDepth == 0;
            }
            finally
            {
                QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
            }
        }
        finally
        {
            if (rentedShardIndexes is not null)
            {
                ArrayPool<int>.Shared.Return(rentedShardIndexes);
            }
        }

        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        QuaternaryCore.RethrowIfFailed(failure);
    }

    /// <summary>Clears every shard, the count, and the indexes while all shard locks are held.</summary>
    private void ClearShards()
    {
        for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
        {
            _quads[i].Clear();
        }

        QuaternaryCore.ClearIndices(_state);
    }

    /// <summary>Ensures each shard can accept its prepared additions without resizing.</summary>
    /// <param name="shardCounts">The number of additions prepared for each shard.</param>
    private void EnsureShardCapacities(ReadOnlySpan<int> shardCounts)
    {
        for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
        {
            if (shardCounts[i] == 0)
            {
                continue;
            }

            var quad = _quads[i];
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
        Span<int> shardTotals = stackalloc int[QuaternaryCore.FixedShardCount];
        shardTotals.Clear();
        for (var i = 0; i < items.Length; i++)
        {
            shardTotals[GetShardIndex(items[i])]++;
        }

        var counts = new Dictionary<T, int>?[QuaternaryCore.FixedShardCount];
        for (var i = 0; i < items.Length; i++)
        {
            var shard = GetShardIndex(items[i]);
            AddRemoveCount(shard, items[i], counts, shardTotals[shard]);
        }

        var removed = 0;
        var notify = false;
        Exception? failure = null;
        try
        {
            QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
            try
            {
                QuaternaryCore.ThrowIfDisposed(_state);
                var before = QuaternaryCore.SumShardCounts(_state);
                try
                {
                    removed = RemoveCountedItemsLocked(counts, items.Length, out failure);
                }
                finally
                {
                    // Hashing a stored item runs user code, so a removal can stop part-way and still have changed the list.
                    notify = QuaternaryCore.SumShardCounts(_state) != before && _state.DeferralDepth == 0;
                }
            }
            finally
            {
                QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
            }
        }
        finally
        {
            QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        }

        QuaternaryCore.RethrowIfFailed(failure);
        return removed;
    }

    /// <summary>Removes the counted items from every shard and publishes one notification; the caller holds all write locks.</summary>
    /// <param name="counts">How many copies of each item to remove, per shard.</param>
    /// <param name="requested">The total number of copies requested.</param>
    /// <param name="failure">Receives the first exception a key selector threw while the indexes were updated, or <see langword="null"/>.</param>
    /// <returns>The number of items removed.</returns>
    /// <remarks>If user code throws part-way, the items removed so far are still counted, indexed and announced before the exception propagates.</remarks>
    private int RemoveCountedItemsLocked(Dictionary<T, int>?[] counts, int requested, out Exception? failure)
    {
        failure = null;
        var observed = QuaternaryCore.HasChangeObservers(_state);
        var before = QuaternaryCore.SumShardCounts(_state);
        var buffer = RentRemovalBuffer(observed, Math.Min(requested, before));
        var removed = 0;
        try
        {
            for (var shard = 0; shard < QuaternaryCore.FixedShardCount; shard++)
            {
                removed += RemoveCountedFromShard(shard, counts[shard], buffer, removed);
            }
        }
        finally
        {
            removed = before - QuaternaryCore.SumShardCounts(_state);
            if (removed > 0)
            {
                failure = IndexRemovedItems(buffer, removed);
                PublishRemoved(observed ? buffer : null, removed);
            }

            if (buffer is not null && !observed)
            {
                ArrayPool<T>.Shared.Return(buffer, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
            }
        }

        return removed;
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

        return QuaternaryCore.HasIndexes(_state) ? ArrayPool<T>.Shared.Rent(limit) : null;
    }

    /// <summary>Removes the counted copies from one shard.</summary>
    /// <param name="shard">The shard to process.</param>
    /// <param name="shardCounts">The copies to remove from this shard, or <see langword="null"/> when none.</param>
    /// <param name="buffer">The buffer receiving removed items, or <see langword="null"/>.</param>
    /// <param name="offset">The buffer position at which this shard starts writing.</param>
    /// <returns>The number of items removed from the shard.</returns>
    private int RemoveCountedFromShard(int shard, Dictionary<T, int>? shardCounts, T[]? buffer, int offset) =>
        shardCounts is null ? 0 : _quads[shard].RemoveMatching(shardCounts, buffer is null ? default : buffer.AsSpan(offset));

    /// <summary>Notifies the indexes of every removed item.</summary>
    /// <param name="buffer">The buffer holding the removed items, or <see langword="null"/>.</param>
    /// <param name="removed">The number of removed items.</param>
    /// <returns>The first exception a key selector threw, or <see langword="null"/>; every item is still removed from the indexes that can key it.</returns>
    private Exception? IndexRemovedItems(T[]? buffer, int removed)
    {
        if (buffer is null || !QuaternaryCore.HasIndexes(_state))
        {
            return null;
        }

        Exception? failure = null;
        for (var i = 0; i < removed; i++)
        {
            var indexFailure = QuaternaryCore.IndexRemoved(_state, buffer[i]);
            failure ??= indexFailure;
        }

        return failure;
    }

    /// <summary>Publishes a removal batch when the buffer is publishable; otherwise only advances the version.</summary>
    /// <param name="publishable">A plain array holding the removed items, or <see langword="null"/> when nobody is listening.</param>
    /// <param name="removed">The number of removed items.</param>
    private void PublishRemoved(T[]? publishable, int removed)
    {
        if (publishable is null)
        {
            QuaternaryCore.AdvanceVersion(_state, 0);
            return;
        }

        QuaternaryCore.PublishOwnedBatchLocked(_state, 0, CacheAction.BatchRemoved, publishable, removed);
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
        public int Count => QuaternaryCore.SumShardCounts(_parent._state);

        /// <summary>Gets a value indicating whether the collection is read-only.</summary>
        public bool IsReadOnly => false;

        /// <summary>Adds the specified item to the collection.</summary>
        /// <param name="item">The item to add to the collection.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(T item)
        {
            _parent._quads[GetShardIndex(item)].Add(item);

            // The edit still commits and announces what it changed when the exception leaves the action.
            QuaternaryCore.RethrowIfFailed(QuaternaryCore.IndexAdded(_parent._state, item));
        }

        /// <summary>Removes the specified item from the collection.</summary>
        /// <param name="item">The item to remove from the collection.</param>
        /// <returns>true if the item was successfully removed; otherwise, false.</returns>
        public bool Remove(T item)
        {
            if (!_parent._quads[GetShardIndex(item)].Remove(item))
            {
                return false;
            }

            QuaternaryCore.RethrowIfFailed(QuaternaryCore.IndexRemoved(_parent._state, item));
            return true;
        }

        /// <summary>Removes all items from the collection, including all shards and associated indices.</summary>
        public void Clear()
        {
            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                _parent._quads[i].Clear();
            }

            QuaternaryCore.ClearIndices(_parent._state);
        }

        /// <summary>Determines whether the collection contains a specific value.</summary>
        /// <param name="item">The value to locate in the collection.</param>
        /// <returns>true if the item is found in the collection; otherwise, false.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Contains(T item) => _parent._quads[GetShardIndex(item)].Contains(item);

        /// <summary>Copies the elements of the collection to the specified array, starting at the specified array index.</summary>
        /// <param name="array">The one-dimensional array that is the destination of the elements copied from the collection.</param>
        /// <param name="arrayIndex">The zero-based index in the destination array at which copying begins.</param>
        public void CopyTo(T[] array, int arrayIndex)
        {
            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                var quad = _parent._quads[i];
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
