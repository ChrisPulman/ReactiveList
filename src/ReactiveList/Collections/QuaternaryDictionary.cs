// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
/// <remarks>Items are partitioned across four shards, each guarded by its own reader-writer lock. Operations that touch several
/// shards take the locks in ascending shard order. Change notifications are queued while the shard lock is still held, so
/// observers see changes in the order they happened, and are delivered by a single background reader. After <see cref="Dispose"/>
/// every operation that reads or writes items throws <see cref="ObjectDisposedException"/>. Enumeration, <see cref="ToArray"/>,
/// <see cref="Keys"/> and <see cref="Values"/> work on a point-in-time copy, so a consumer can call back into the dictionary
/// while enumerating. The callbacks given to <see cref="Edit"/> run while every shard is locked and must not call back into
/// the dictionary.</remarks>
[System.Diagnostics.DebuggerDisplay("QuaternaryDictionary: {Count}")]
[SkipLocalsInit]
public sealed class QuaternaryDictionary<TKey, TValue> : IQuaternaryDictionary<TKey, TValue>, IVersionedSnapshotSource<KeyValuePair<TKey, TValue>>, INotifyPropertyChanged, IReactiveSourceWithOptions
    where TKey : notnull
{
    /// <summary>The default view throttle interval in milliseconds.</summary>
    private const int DefaultThrottleMs = 50;

    /// <summary>Initial capacity used for buffers that collect removed entries.</summary>
    private const int InitialRemovalBufferSize = 16;

    /// <summary>Multiplier applied when a removal buffer grows.</summary>
    private const int CapacityGrowthFactor = 2;

    /// <summary>Largest buffer allocated on the stack.</summary>
    private const int StackAllocationThreshold = 1024;

    /// <summary>The typed shard containers.</summary>
    private readonly QuadDictionary<TKey, TValue>[] _quads;

    /// <summary>The shared collection state.</summary>
    private readonly QuaternaryState<KeyValuePair<TKey, TValue>, TValue> _state;

    /// <summary>The shard locks, cached from the state to save an indirection on hot paths.</summary>
    private readonly ReaderWriterLockSlim[] _locks;

    /// <summary>Initializes a new instance of the <see cref="QuaternaryDictionary{TKey, TValue}"/> class.</summary>
    /// <remarks>This constructor captures the current synchronization context, which is typically associated
    /// with the UI thread in WPF or Windows Forms applications. Legacy collection-changed handlers are raised on it.</remarks>
    public QuaternaryDictionary()
    {
        QuadDictionary<TKey, TValue> first = [];
        QuadDictionary<TKey, TValue> second = [];
        QuadDictionary<TKey, TValue> third = [];
        QuadDictionary<TKey, TValue> fourth = [];
        _quads = [first, second, third, fourth];
        _state = QuaternaryCore.CreateState<KeyValuePair<TKey, TValue>, TValue>([first, second, third, fourth], nameof(QuaternaryDictionary<,>));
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

    /// <summary>Gets the total number of entries contained in all shards.</summary>
    /// <remarks>Each shard keeps its own count, so the value is exact only while no writer is running.</remarks>
    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => QuaternaryCore.Count(_state);
    }

    /// <summary>Gets a value indicating whether the collection is read-only.</summary>
    public bool IsReadOnly => false;

    /// <summary>Gets an observable sequence that emits cache change notifications as they occur.</summary>
    /// <remarks>
    /// This is the primary observable for change notifications. It provides all change information
    /// including single entry changes and batch operations. An observer that throws from <c>OnNext</c> is unsubscribed and
    /// receives the exception through its own <c>OnError</c>; other observers are unaffected. Subscribing to a disposed
    /// collection completes immediately, and disposing the collection completes the stream after queued notifications are delivered.
    /// </remarks>
    public IObservable<CacheNotify<KeyValuePair<TKey, TValue>>> Stream => QuaternaryEvents.GetStream(_state);

    /// <inheritdoc/>
    public IObservable<VersionedNotification<KeyValuePair<TKey, TValue>>> VersionedStream => QuaternaryEvents.GetVersionedStream(_state);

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

    /// <summary>Gets a collection containing all keys from the underlying quads.</summary>
    public ICollection<TKey> Keys =>
        CollectLocked<TKey>(static (shard, list) => shard.CopyKeysTo(list));

    /// <summary>Gets a collection containing all values from the underlying quads.</summary>
    public ICollection<TValue> Values =>
        CollectLocked<TValue>(static (shard, list) => shard.CopyValuesTo(list));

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
        var notify = false;
        Exception? failure = null;
        _locks[idx].EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            if (_quads[idx].TryAdd(key, value))
            {
                QuaternaryCore.AddToShardCount(_state, idx, 1);

                // A throwing key selector must not stop the change from being committed and announced.
                failure = QuaternaryCore.IndexAdded(_state, value);
                QuaternaryCore.PublishLocked(_state, idx, CacheAction.Added, new(key, value));
                added = true;
                notify = _state.DeferralDepth == 0;
            }
        }
        finally
        {
            _locks[idx].ExitWriteLock();
        }

        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        QuaternaryCore.RethrowIfFailed(failure);

        return added;
    }

    /// <summary>Adds a new entry or updates existing value.</summary>
    /// <param name="key">The key to add or update.</param>
    /// <param name="value">The value to associate with the key.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddOrUpdate(TKey key, TValue value)
    {
        var idx = GetShard(key);
        bool notify;
        Exception? failure;
        _locks[idx].EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);

            // Direct ref access avoids a second lookup. The value is stored before the indexes run, so a throwing key
            // selector cannot leave the entry, the count or the notification behind.
            ref var valueRef = ref _quads[idx].GetValueRefOrAddDefault(key, out var exists);
            if (exists)
            {
                var previous = valueRef!;
                valueRef = value;
                failure = QuaternaryCore.IndexReplaced(_state, previous, value);
                QuaternaryCore.PublishLocked(_state, idx, CacheAction.Updated, new(key, value), new(key, previous));
            }
            else
            {
                valueRef = value;
                QuaternaryCore.AddToShardCount(_state, idx, 1);
                failure = QuaternaryCore.IndexAdded(_state, value);
                QuaternaryCore.PublishLocked(_state, idx, CacheAction.Added, new(key, value));
            }

            notify = _state.DeferralDepth == 0;
        }
        finally
        {
            _locks[idx].ExitWriteLock();
        }

        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        QuaternaryCore.RethrowIfFailed(failure);
    }

    /// <summary>Removes the value with the specified key from the collection.</summary>
    /// <param name="key">The key of the element to remove.</param>
    /// <returns>true if the element was removed; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(TKey key)
    {
        var idx = GetShard(key);
        var removed = false;
        var notify = false;
        Exception? failure = null;
        _locks[idx].EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            if (_quads[idx].Remove(key, out var val))
            {
                QuaternaryCore.AddToShardCount(_state, idx, -1);
                failure = QuaternaryCore.IndexRemoved(_state, val);
                QuaternaryCore.PublishLocked(_state, idx, CacheAction.Removed, new(key, val));
                removed = true;
                notify = _state.DeferralDepth == 0;
            }
        }
        finally
        {
            _locks[idx].ExitWriteLock();
        }

        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        QuaternaryCore.RethrowIfFailed(failure);

        return removed;
    }

    /// <summary>Removes the specified key/value pair from the collection.</summary>
    /// <param name="item">The key/value pair to remove.</param>
    /// <returns>true if removed; otherwise, false.</returns>
    /// <remarks>The pair is removed only when the stored value equals <paramref name="item"/>'s value; the check and removal are atomic.</remarks>
    public bool Remove(KeyValuePair<TKey, TValue> item)
    {
        var idx = GetShard(item.Key);
        var removed = false;
        var notify = false;
        Exception? failure = null;
        _locks[idx].EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            if (_quads[idx].TryGetValue(item.Key, out var current)
                && EqualityComparer<TValue>.Default.Equals(current, item.Value)
                && _quads[idx].Remove(item.Key, out var val))
            {
                QuaternaryCore.AddToShardCount(_state, idx, -1);
                failure = QuaternaryCore.IndexRemoved(_state, val);
                QuaternaryCore.PublishLocked(_state, idx, CacheAction.Removed, new(item.Key, val));
                removed = true;
                notify = _state.DeferralDepth == 0;
            }
        }
        finally
        {
            _locks[idx].ExitWriteLock();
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
    /// <exception cref="ObjectDisposedException">The dictionary is disposed.</exception>
    /// <remarks>Writes are immediately visible to readers. If the dictionary changed, it publishes one reset when notifications resume.
    /// Open and release deferrals outside callbacks that run under a shard lock.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public NotificationDeferral DeferNotifications() => QuaternaryDeferrals.Begin(_state, ResumeNotifications);

    /// <summary>Releases all resources used by the current instance.</summary>
    /// <remarks>Disposal is idempotent and safe to call from several threads. The shards are released under their write locks,
    /// so an operation already running finishes first and later operations throw <see cref="ObjectDisposedException"/>.
    /// The notification stream completes after the notifications already queued are delivered.</remarks>
    public void Dispose() => _ = QuaternaryCore.Dispose(_state);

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
        _locks[idx].EnterReadLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            var found = _quads[idx].TryGetValue(key, out var result);
            value = result!;
            return found;
        }
        finally
        {
            _locks[idx].ExitReadLock();
        }
    }

    /// <summary>Adds a collection of key/value pairs to the cache in a single batch operation.</summary>
    /// <param name="pairs">The collection of key/value pairs to add.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pairs"/> is <see langword="null"/>.</exception>
    /// <remarks>An existing key has its value replaced. When a key repeats, the last occurrence wins.</remarks>
    public void AddRange(IEnumerable<KeyValuePair<TKey, TValue>> pairs)
    {
        ArgumentExceptionHelper.ThrowIfNull(pairs);

        if (pairs is KeyValuePair<TKey, TValue>[] array)
        {
            AddRangeCore(array);
            return;
        }

        if (pairs is ICollection<KeyValuePair<TKey, TValue>> sized)
        {
            var copy = new KeyValuePair<TKey, TValue>[sized.Count];
            sized.CopyTo(copy, 0);
            AddRangeCore(copy);
            return;
        }

        AddRangeCore([.. pairs]);
    }

    /// <summary>Adds a secondary index for values using the specified key selector function.</summary>
    /// <typeparam name="TIndexKey">The type of the index key.</typeparam>
    /// <param name="indexName">The unique name of the index to add.</param>
    /// <param name="keySelector">A function that extracts the index key from a value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="indexName"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <remarks>The index is built and registered while every shard is write-locked, so no entry is missed. An existing
    /// index with the same name is replaced. If <paramref name="keySelector"/> throws while the index is built, the index is not registered.
    /// If it throws later, during a mutation, the mutation is still committed and announced, the index does not hold that value,
    /// and the exception propagates to the caller after the change is complete.</remarks>
    public void AddValueIndex<TIndexKey>(string indexName, Func<TValue, TIndexKey> keySelector)
        where TIndexKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        ArgumentExceptionHelper.ThrowIfNull(keySelector);

        var index = new SecondaryIndex<TValue, TIndexKey>(keySelector);
        QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                foreach (var entry in _quads[i])
                {
                    index.OnAdded(entry.Value);
                }
            }

            QuaternaryCore.RegisterIndex(_state, indexName, index);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
        }
    }

    /// <summary>Retrieves all values that match the specified key in the given secondary value index.</summary>
    /// <typeparam name="TIndexKey">The type of the key used to query the secondary index.</typeparam>
    /// <param name="indexName">The name of the secondary index to query.</param>
    /// <param name="key">The key value to search for within the specified index.</param>
    /// <returns>An enumerable collection of values that match the specified key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="indexName"/> is <see langword="null"/>.</exception>
    public IEnumerable<TValue> GetValuesBySecondaryIndex<TIndexKey>(string indexName, TIndexKey key)
        where TIndexKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        QuaternaryCore.ThrowIfDisposed(_state);

        return _state.Indices.TryGetValue(indexName, out var idx) && idx is SecondaryIndex<TValue, TIndexKey> typedIdx ? typedIdx.Lookup(key) : [];
    }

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
        !_state.Indices.TryGetValue(indexName, out var idx) || idx is not SecondaryIndex<TValue, TIndexKey>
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
        _state.Indices.TryGetValue(indexName, out var idx)
        && (idx is SecondaryIndex<TValue, TIndexKey> typedIdx ? typedIdx.MatchesTypedKey(value, key) : idx.MatchesKey(value, key));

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
    /// <exception cref="ArgumentNullException"><paramref name="keys"/> is <see langword="null"/>.</exception>
    public void RemoveKeys(IEnumerable<TKey> keys)
    {
        ArgumentExceptionHelper.ThrowIfNull(keys);

        if (keys is TKey[] array)
        {
            RemoveKeysCore(array);
            return;
        }

        if (keys is ICollection<TKey> sized)
        {
            var copy = new TKey[sized.Count];
            sized.CopyTo(copy, 0);
            RemoveKeysCore(copy);
            return;
        }

        RemoveKeysCore([.. keys]);
    }

    /// <summary>Removes all entries that match the specified predicate from the dictionary.</summary>
    /// <param name="predicate">A function that returns true for entries that should be removed.</param>
    /// <returns>The number of entries removed from the dictionary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    /// <remarks>The predicate runs on a point-in-time copy of each shard outside the locks, so it may read the dictionary.
    /// An entry whose value changed after the copy was taken is kept.</remarks>
    public int RemoveMany(Func<KeyValuePair<TKey, TValue>, bool> predicate)
    {
        ArgumentExceptionHelper.ThrowIfNull(predicate);

        var totalRemoved = 0;
        var notify = false;
        Exception? failure = null;
        try
        {
            for (var shard = 0; shard < QuaternaryCore.FixedShardCount; shard++)
            {
                totalRemoved += RemoveManyFromShard(shard, predicate, ref notify, ref failure);
            }
        }
        finally
        {
            QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        }

        QuaternaryCore.RethrowIfFailed(failure);

        return totalRemoved;
    }

    /// <summary>Performs a batch edit operation on the dictionary, ensuring only a single change notification is emitted.</summary>
    /// <param name="editAction">An action that receives the dictionary interface to perform modifications.</param>
    /// <exception cref="ArgumentNullException"><paramref name="editAction"/> is <see langword="null"/>.</exception>
    /// <remarks>The action runs while every shard is write-locked, so it must not call back into the dictionary. If it throws,
    /// the edits made so far stay applied, the count and indexes are updated, and the notification is still emitted.</remarks>
    public void Edit(Action<IDictionary<TKey, TValue>> editAction)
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
                    editAction(new QuaternaryDictEditWrapper(this));
                }
                finally
                {
                    QuaternaryCore.SyncShardCounts(_state);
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

    /// <summary>Copies the elements of the collection to an array.</summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The starting index in the array.</param>
    /// <exception cref="ArgumentNullException">Thrown when array is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="arrayIndex"/> is negative.</exception>
    /// <exception cref="ArgumentException">The destination does not have room for every element.</exception>
    public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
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

            FillLocked(array, arrayIndex);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Returns an array containing all entries in the dictionary.</summary>
    /// <returns>An array that contains all entries. The array is empty if the dictionary contains no entries.</returns>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    public KeyValuePair<TKey, TValue>[] ToArray()
    {
        QuaternaryCore.ThrowIfDisposed(_state);
        return Count == 0 ? [] : CopyVersioned(out _);
    }

    /// <inheritdoc/>
    public KeyValuePair<TKey, TValue>[] CopyVersioned(out long version)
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

    /// <summary>Determines whether the dictionary contains the specified key.</summary>
    /// <param name="key">The key to locate.</param>
    /// <returns>true if the key exists; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(TKey key) => TryGetValue(key, out _);

    /// <summary>Returns an enumerator over a point-in-time copy of the dictionary.</summary>
    /// <returns>An enumerator for the collection.</returns>
    /// <remarks>No lock is held while the enumerator is in use. Dispose the enumerator to return its buffer to the pool.</remarks>
    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            var count = QuaternaryCore.SumShardCounts(_state);
            var buffer = ArrayPool<KeyValuePair<TKey, TValue>>.Shared.Rent(count);
            FillLocked(buffer, 0);
            return new PooledSnapshotEnumerator<KeyValuePair<TKey, TValue>>(buffer, count);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Returns an enumerator that iterates through the collection.</summary>
    /// <returns>An <see cref="IEnumerator"/> object that can be used to iterate through the collection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Calculates the shard index for the specified key.</summary>
    /// <param name="key">The key for which to determine the shard index. Must not be null.</param>
    /// <returns>The zero-based index of the shard to which the key is assigned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetShard(TKey key) => ShardHash.GetShardIndex4(key);

    /// <summary>Calculates the shard index for a key/value entry.</summary>
    /// <param name="entry">The key/value entry.</param>
    /// <returns>The zero-based index of the shard to which the entry is assigned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetEntryShard(KeyValuePair<TKey, TValue> entry) => ShardHash.GetShardIndex4(entry.Key);

    /// <summary>Copies the dictionary while all shard locks are held.</summary>
    /// <returns>The entries in shard order.</returns>
    private KeyValuePair<TKey, TValue>[] CopyLocked()
    {
        var total = QuaternaryCore.SumShardCounts(_state);
        if (total == 0)
        {
            return [];
        }

        var result = new KeyValuePair<TKey, TValue>[total];
        FillLocked(result, 0);
        return result;
    }

    /// <summary>Releases the token and reports any deferred property changes outside the shard locks.</summary>
    /// <param name="release">The shared token state.</param>
    private void ResumeNotifications(NotificationDeferralState release)
    {
        var notify = QuaternaryDeferrals.End(_state, release, CopyLocked);
        QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
    }

    /// <summary>Collects a projection of every shard while holding all read locks.</summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="copyShard">Copies projected items from one shard into the destination list.</param>
    /// <returns>A list holding the projection of every entry.</returns>
    private List<TResult> CollectLocked<TResult>(Action<QuadDictionary<TKey, TValue>, List<TResult>> copyShard)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            return QuaternaryShardHelpers.CollectFromShardsUnsafe(_quads, QuaternaryCore.SumShardCounts(_state), copyShard);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Copies every entry into <paramref name="destination"/>; the caller holds all read locks.</summary>
    /// <param name="destination">The array to fill.</param>
    /// <param name="offset">The index of the first slot to write.</param>
    private void FillLocked(KeyValuePair<TKey, TValue>[] destination, int offset)
    {
        for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
        {
            foreach (var entry in _quads[i])
            {
                destination[offset] = entry;
                offset++;
            }
        }
    }

    /// <summary>Removes the entries of one shard that match a predicate evaluated outside the lock.</summary>
    /// <param name="shardIndex">The shard to process.</param>
    /// <param name="predicate">The predicate selecting entries to remove.</param>
    /// <param name="notify">Records whether a removal committed outside a deferral.</param>
    /// <param name="failure">Records the first exception a key selector threw while the indexes were updated.</param>
    /// <returns>The number of removed entries.</returns>
    private int RemoveManyFromShard(int shardIndex, Func<KeyValuePair<TKey, TValue>, bool> predicate, ref bool notify, ref Exception? failure)
    {
        var copy = RentShardCopy(shardIndex, out var copied);
        KeyValuePair<TKey, TValue>[]? matches = null;
        var matchCount = 0;
        try
        {
            for (var i = 0; i < copied; i++)
            {
                if (predicate(copy[i]))
                {
                    QuaternaryShardHelpers.AppendPooled(ref matches, ref matchCount, copy[i], InitialRemovalBufferSize, CapacityGrowthFactor);
                }
            }

            return matchCount == 0 ? 0 : RemoveMatchedEntries(shardIndex, matches!, matchCount, ref notify, ref failure);
        }
        finally
        {
            ArrayPool<KeyValuePair<TKey, TValue>>.Shared.Return(copy, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<KeyValuePair<TKey, TValue>>());
            if (matches is not null)
            {
                ArrayPool<KeyValuePair<TKey, TValue>>.Shared.Return(matches, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<KeyValuePair<TKey, TValue>>());
            }
        }
    }

    /// <summary>Copies one shard into a rented array under its read lock.</summary>
    /// <param name="shardIndex">The shard to copy.</param>
    /// <param name="count">Receives the number of entries copied.</param>
    /// <returns>A rented array the caller must return.</returns>
    private KeyValuePair<TKey, TValue>[] RentShardCopy(int shardIndex, out int count)
    {
        _locks[shardIndex].EnterReadLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            var quad = _quads[shardIndex];
            count = quad.Count;
            var buffer = ArrayPool<KeyValuePair<TKey, TValue>>.Shared.Rent(count);
            var position = 0;
            foreach (var entry in quad)
            {
                buffer[position] = entry;
                position++;
            }

            return buffer;
        }
        finally
        {
            _locks[shardIndex].ExitReadLock();
        }
    }

    /// <summary>Removes matched entries from a shard when their values are unchanged, publishing under the shard lock.</summary>
    /// <param name="shardIndex">The shard to update.</param>
    /// <param name="matches">The entries chosen by the predicate.</param>
    /// <param name="matchCount">The number of valid entries in <paramref name="matches"/>.</param>
    /// <param name="notify">Records whether a removal committed outside a deferral.</param>
    /// <param name="failure">Records the first exception a key selector threw while the indexes were updated.</param>
    /// <returns>The number of removed entries.</returns>
    private int RemoveMatchedEntries(int shardIndex, KeyValuePair<TKey, TValue>[] matches, int matchCount, ref bool notify, ref Exception? failure)
    {
        _locks[shardIndex].EnterWriteLock();
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);
            var quad = _quads[shardIndex];
            var removedEntries = QuaternaryCore.HasChangeObservers(_state) ? new KeyValuePair<TKey, TValue>[matchCount] : null;
            var removed = 0;
            try
            {
                for (var i = 0; i < matchCount; i++)
                {
                    if (!quad.TryGetValue(matches[i].Key, out var current)
                        || !EqualityComparer<TValue>.Default.Equals(current, matches[i].Value)
                        || !quad.Remove(matches[i].Key, out var value))
                    {
                        continue;
                    }

                    if (removedEntries is not null)
                    {
                        removedEntries[removed] = matches[i];
                    }

                    removed++;
                    var indexFailure = QuaternaryCore.IndexRemoved(_state, value);
                    failure ??= indexFailure;
                }
            }
            finally
            {
                // Key and value equality run user code, so the loop can stop part-way with entries already removed.
                QuaternaryCore.AddToShardCount(_state, shardIndex, -removed);
                PublishRemovedEntries(shardIndex, removedEntries, removed);
                notify |= removed > 0 && _state.DeferralDepth == 0;
            }

            return removed;
        }
        finally
        {
            _locks[shardIndex].ExitWriteLock();
        }
    }

    /// <summary>Publishes the removed entries; call while the shard lock is held.</summary>
    /// <param name="shard">The shard whose write lock the caller holds.</param>
    /// <param name="removedEntries">The removed entries, or <see langword="null"/> when nobody was listening.</param>
    /// <param name="removed">The number of removed entries.</param>
    private void PublishRemovedEntries(int shard, KeyValuePair<TKey, TValue>[]? removedEntries, int removed)
    {
        if (removed == 0)
        {
            return;
        }

        if (removedEntries is null)
        {
            QuaternaryCore.AdvanceVersion(_state, shard);
            return;
        }

        QuaternaryCore.PublishOwnedBatchLocked(_state, shard, CacheAction.BatchRemoved, removedEntries, removed);
    }

    /// <summary>Adds or updates the specified entries across the shards and publishes one notification.</summary>
    /// <param name="items">The entries to store.</param>
    private void AddRangeCore(KeyValuePair<TKey, TValue>[] items)
    {
        var count = items.Length;
        if (count == 0)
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
            var itemsSpan = items.AsSpan();
            _ = QuaternaryShardHelpers.PartitionSpan(itemsSpan, shardIndexes, shardCounts, GetEntryShard);

            QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
            try
            {
                QuaternaryCore.ThrowIfDisposed(_state);
                EnsureShardCapacities(shardCounts);
                var added = AddPreparedItems(itemsSpan, shardIndexes, ref failure);
                QuaternaryCore.SyncShardCounts(_state);
                QuaternaryCore.PublishBatchLocked(_state, 0, CacheAction.BatchAdded, itemsSpan, includesReplacements: added != count);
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

            var dictionary = _quads[i];
            dictionary.EnsureCapacity(dictionary.Count + shardCounts[i]);
        }
    }

    /// <summary>Adds prepared items directly to their shards.</summary>
    /// <param name="items">The items to add.</param>
    /// <param name="shardIndexes">The precomputed shard for each item.</param>
    /// <param name="failure">Records the first exception a key selector threw while the indexes were updated.</param>
    /// <returns>The number of newly added keys.</returns>
    private int AddPreparedItems(ReadOnlySpan<KeyValuePair<TKey, TValue>> items, ReadOnlySpan<int> shardIndexes, ref Exception? failure)
    {
        var added = 0;
        for (var i = 0; i < items.Length; i++)
        {
            added += AddOrUpdatePreparedItem(items[i], shardIndexes[i], out var indexFailure);
            failure ??= indexFailure;
        }

        return added;
    }

    /// <summary>Adds or updates one item after its shard has been selected and locked.</summary>
    /// <param name="item">The key/value pair to store.</param>
    /// <param name="shardIndex">The precomputed shard index.</param>
    /// <param name="failure">Receives the exception a key selector threw while the indexes were updated, or <see langword="null"/>.</param>
    /// <returns>One for a new key; otherwise, zero.</returns>
    /// <remarks>The value is stored before the indexes run, so a throwing key selector cannot leave the entry half written.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AddOrUpdatePreparedItem(KeyValuePair<TKey, TValue> item, int shardIndex, out Exception? failure)
    {
        ref var value = ref _quads[shardIndex].GetValueRefOrAddDefault(item.Key, out var exists);
        var previous = value;
        value = item.Value;
        failure = exists
            ? QuaternaryCore.IndexReplaced(_state, previous!, item.Value)
            : QuaternaryCore.IndexAdded(_state, item.Value);
        return exists ? 0 : 1;
    }

    /// <summary>Removes the specified keys, updating the count, indexes and notifications under all shard locks.</summary>
    /// <param name="keys">The keys to remove. Keys that do not exist are ignored.</param>
    private void RemoveKeysCore(TKey[] keys)
    {
        if (keys.Length == 0)
        {
            return;
        }

        var removed = 0;
        var notify = false;
        Exception? failure = null;
        QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
        try
        {
            QuaternaryCore.ThrowIfDisposed(_state);

            // The buffer is only built when someone is listening; a subscriber arriving mid-removal misses this event.
            var removedEntries = QuaternaryCore.HasChangeObservers(_state) ? new KeyValuePair<TKey, TValue>[keys.Length] : null;
            try
            {
                for (var i = 0; i < keys.Length; i++)
                {
                    if (!_quads[GetShard(keys[i])].Remove(keys[i], out var val))
                    {
                        continue;
                    }

                    if (removedEntries is not null)
                    {
                        removedEntries[removed] = new(keys[i], val);
                    }

                    removed++;
                    var indexFailure = QuaternaryCore.IndexRemoved(_state, val);
                    failure ??= indexFailure;
                }
            }
            finally
            {
                // Hashing a key runs user code, so the loop can stop part-way with entries already removed.
                QuaternaryCore.SyncShardCounts(_state);
                PublishRemovedEntries(0, removedEntries, removed);
                notify = removed > 0 && _state.DeferralDepth == 0;
            }
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
            QuaternaryCore.RaisePropertyChanged(PropertyChanged, this, notify);
        }

        QuaternaryCore.RethrowIfFailed(failure);
    }

    /// <summary>Internal wrapper for Edit operations that bypasses locking and notifications.</summary>
    private sealed class QuaternaryDictEditWrapper : IDictionary<TKey, TValue>
    {
        /// <summary>The dictionary whose shards are edited.</summary>
        private readonly QuaternaryDictionary<TKey, TValue> _parent;

        /// <summary>Initializes a new instance of the <see cref="QuaternaryDictEditWrapper"/> class.</summary>
        /// <param name="parent">The dictionary being edited.</param>
        internal QuaternaryDictEditWrapper(QuaternaryDictionary<TKey, TValue> parent) => _parent = parent;

        /// <summary>Gets a copy of all keys in the dictionary.</summary>
        public ICollection<TKey> Keys =>
            QuaternaryShardHelpers.CollectFromShardsUnsafe<QuadDictionary<TKey, TValue>, TKey>(
                _parent._quads,
                Count,
                static (shard, list) => shard.CopyKeysTo(list));

        /// <summary>Gets a copy of all values in the dictionary.</summary>
        public ICollection<TValue> Values =>
            QuaternaryShardHelpers.CollectFromShardsUnsafe<QuadDictionary<TKey, TValue>, TValue>(
                _parent._quads,
                Count,
                static (shard, list) => shard.CopyValuesTo(list));

        /// <summary>Gets the total number of elements contained in all shards.</summary>
        public int Count => QuaternaryCore.SumShardCounts(_parent._state);

        /// <summary>Gets a value indicating whether the collection is read-only.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets or sets the value associated with the specified key.</summary>
        /// <param name="key">The key whose value to get or set.</param>
        /// <returns>The value associated with the specified key.</returns>
        public TValue this[TKey key]
        {
            get => _parent._quads[GetShard(key)][key];

            set
            {
                _ = _parent.AddOrUpdatePreparedItem(new(key, value), GetShard(key), out var failure);

                // The edit still commits and announces what it changed when the exception leaves the action.
                QuaternaryCore.RethrowIfFailed(failure);
            }
        }

        /// <summary>Adds the specified key and value to the collection.</summary>
        /// <param name="key">The key associated with the value to add.</param>
        /// <param name="value">The value to add to the collection.</param>
        public void Add(TKey key, TValue value)
        {
            _parent._quads[GetShard(key)].Add(key, value);
            QuaternaryCore.RethrowIfFailed(QuaternaryCore.IndexAdded(_parent._state, value));
        }

        /// <summary>Adds the specified key/value pair to the collection.</summary>
        /// <param name="item">The key/value pair to add to the collection.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

        /// <summary>Determines whether the dictionary contains an element with the specified key.</summary>
        /// <param name="key">The key to locate in the dictionary.</param>
        /// <returns><see langword="true"/> if the key exists; otherwise, <see langword="false"/>.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool ContainsKey(TKey key) => _parent._quads[GetShard(key)].ContainsKey(key);

        /// <summary>Removes the value with the specified key from the collection.</summary>
        /// <param name="key">The key of the element to remove.</param>
        /// <returns>true if the element is successfully found and removed; otherwise, false.</returns>
        public bool Remove(TKey key)
        {
            if (!_parent._quads[GetShard(key)].Remove(key, out var val))
            {
                return false;
            }

            QuaternaryCore.RethrowIfFailed(QuaternaryCore.IndexRemoved(_parent._state, val));
            return true;
        }

        /// <summary>Removes the specified key/value pair when both match.</summary>
        /// <param name="item">The key/value pair to remove from the collection.</param>
        /// <returns>true if the key/value pair was found and removed; otherwise, false.</returns>
        public bool Remove(KeyValuePair<TKey, TValue> item) => Contains(item) && Remove(item.Key);

        /// <summary>Attempts to retrieve the value associated with the specified key.</summary>
        /// <param name="key">The key whose value to retrieve.</param>
        /// <param name="value">When this method returns, contains the value associated with the specified key, if found.</param>
        /// <returns>true if the dictionary contains an element with the specified key; otherwise, false.</returns>
#if NETFRAMEWORK
        public bool TryGetValue(TKey key, out TValue value)
#else
        public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
#endif
        {
            var found = _parent._quads[GetShard(key)].TryGetValue(key, out var result);
            value = result!;
            return found;
        }

        /// <summary>Removes all items from the collection, including all associated indexes.</summary>
        public void Clear()
        {
            for (var i = 0; i < QuaternaryCore.FixedShardCount; i++)
            {
                _parent._quads[i].Clear();
            }

            QuaternaryCore.ClearIndices(_parent._state);
        }

        /// <summary>Determines whether the dictionary contains the specified key and value pair.</summary>
        /// <param name="item">The key and value pair to locate; the value is compared with the default equality comparer.</param>
        /// <returns>true if the dictionary contains an element with the specified key and value; otherwise, false.</returns>
        public bool Contains(KeyValuePair<TKey, TValue> item) =>
            TryGetValue(item.Key, out var v) && EqualityComparer<TValue>.Default.Equals(v, item.Value);

        /// <summary>Copies the elements of the collection to the specified array, starting at the given array index.</summary>
        /// <param name="array">The destination array.</param>
        /// <param name="arrayIndex">The zero-based index in the destination array at which copying begins.</param>
        public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
        {
            ArgumentExceptionHelper.ThrowIfNull(array);

            _parent.FillLocked(array, arrayIndex);
        }

        /// <summary>Returns an enumerator over a copy of the key/value pairs in the dictionary.</summary>
        /// <returns>An enumerator for the copied key/value pairs.</returns>
        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
        {
            var copy = new KeyValuePair<TKey, TValue>[Count];
            _parent.FillLocked(copy, 0);
            return ((IEnumerable<KeyValuePair<TKey, TValue>>)copy).GetEnumerator();
        }

        /// <summary>Returns an enumerator that iterates through the collection.</summary>
        /// <returns>An <see cref="IEnumerator"/> object that can be used to iterate through the collection.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
