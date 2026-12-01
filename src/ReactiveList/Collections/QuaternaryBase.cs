// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif
/// <summary>
/// Provides a base class for partitioned, observable collections that support quaternary (four-way) sharding and cache
/// change notifications.
/// </summary>
/// <typeparam name="TItem">The type of items stored in the collection. Must be non-nullable.</typeparam>
/// <typeparam name="TValue">The type used for secondary indexing within the collection.</typeparam>
/// <remarks>
/// Items are partitioned across four shards, each guarded by its own reader-writer lock. Operations that touch several
/// shards take the locks in ascending shard order and release them in reverse order. Change notifications are queued while the
/// shard lock is still held, so observers see changes in the order they happened, and are delivered by a single background reader.
/// After <see cref="Dispose()"/> every operation that reads or writes items throws <see cref="ObjectDisposedException"/>.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("QuaternaryBase: {Count}")]
public abstract class QuaternaryBase<TItem, TValue> : IReactiveSource<TItem>, INotifyPropertyChanged
    where TItem : notnull
{
    /// <summary>The fixed number of shards used by every closed collection type.</summary>
    internal const int FixedShardCount = 4;

    /// <summary>The number of shards used for partitioning.</summary>
    protected static readonly int ShardCount = GetShardCount<TItem>();

    /// <summary>The property name used when the collection indexer changes.</summary>
    private const string ItemArray = "Item[]";

    /// <summary>Cached property-change arguments for <see cref="Count"/>.</summary>
    private static readonly PropertyChangedEventArgs CountPropertyChangedEventArgs = new(nameof(Count));

    /// <summary>Cached property-change arguments for the collection indexer.</summary>
    private static readonly PropertyChangedEventArgs ItemArrayPropertyChangedEventArgs = new(ItemArray);

    /// <summary>Cached arguments reported for every legacy collection change.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetEventArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>The per-shard reader-writer locks.</summary>
    private readonly ReaderWriterLockSlim[] _locks =
    [
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion)
    ];

    /// <summary>The synchronization context captured when this collection was created.</summary>
    private readonly SynchronizationContext? _syncContext;

    /// <summary>The channel used to queue collection notifications.</summary>
    private Channel<QueuedNotification>? _eventChannel;

    /// <summary>The lazily initialized gate protecting event processor startup.</summary>
    private Lock? _eventGate;

    /// <summary>The signal that publishes queued collection notifications.</summary>
    private Signal<CacheNotify<TItem>>? _pipeline;

    /// <summary>The cached observable returned by <see cref="Stream"/>.</summary>
    private StreamSource? _stream;

    /// <summary>The cached adapter returned by <see cref="VersionedSource"/>.</summary>
    private QuaternaryVersionedSource<TItem, TValue>? _versionedSource;

    /// <summary>The currently registered collection-change handlers.</summary>
    private NotifyCollectionChangedEventHandler? _collectionChanged;

    /// <summary>The registered indexes as an array, so mutations can notify them without allocating.</summary>
    private ISecondaryIndex<TValue>[] _indexList = [];

    /// <summary>The current item count.</summary>
    private int _count;

    /// <summary>Indicates whether the event processor has started.</summary>
    private int _eventProcessorStarted;

    /// <summary>The number of active stream subscribers.</summary>
    private int _hasSubscribers;

    /// <summary>Set to one once the collection is disposed.</summary>
    private int _disposed;

    /// <summary>The collection version incremented by each emitted change.</summary>
    private long _version;

    /// <summary>The version of the notification the reader is delivering right now.</summary>
    private long _deliveringVersion;

    /// <summary>Initializes a new instance of the <see cref="QuaternaryBase{TItem, TValue}"/> class.</summary>
    /// <remarks>This constructor captures the current synchronization context, which is typically associated
    /// with the UI thread in WPF or Windows Forms applications. Legacy collection-changed handlers are raised on it.</remarks>
    protected QuaternaryBase()
    {
        // Capture the current synchronization context (UI thread context in WPF/WinForms)
        _syncContext = SynchronizationContext.Current;
    }

    /// <summary>Occurs when the collection changes.</summary>
    /// <remarks>An exception thrown by a handler is isolated: later notifications are still delivered.</remarks>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => AddCollectionChangedHandler(value);

        remove => RemoveCollectionChangedHandler(value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the total number of items contained in all quads.</summary>
    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _count);
    }

    /// <summary>Gets a value indicating whether the collection is read-only.</summary>
    public bool IsReadOnly => false;

    /// <summary>Gets an observable sequence that emits cache change notifications as they occur.</summary>
    /// <remarks>
    /// This is the primary observable for change notifications. It provides all change information
    /// including single item changes and batch operations. The Stream uses a channel-based pipeline
    /// for efficient, low-allocation event delivery. An observer that throws from <c>OnNext</c> is unsubscribed and
    /// receives the exception through its own <c>OnError</c>; other observers are unaffected. Subscribing to a disposed
    /// collection completes immediately, and disposing the collection completes the stream after queued notifications are delivered.
    /// </remarks>
    public IObservable<CacheNotify<TItem>> Stream => Volatile.Read(ref _stream) ?? CreateStream();

    /// <summary>Gets a value indicating whether the object has been disposed.</summary>
    public bool IsDisposed
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _disposed) != 0;
    }

    /// <summary>Gets the current version number of the collection, which is incremented on each modification.</summary>
    /// <remarks>This property can be used for efficient change detection without acquiring locks.
    /// The version is incremented atomically using <see cref="Interlocked.Increment(ref long)"/>.</remarks>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>Gets the version of the notification the background reader is delivering to observers right now.</summary>
    /// <remarks>Only meaningful when read synchronously from inside an observer callback of <see cref="Stream"/>.</remarks>
    internal long NotificationVersion
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _deliveringVersion);
    }

    /// <summary>Gets an adapter that exposes <see cref="CopyVersioned(out long)"/> and <see cref="NotificationVersion"/> through the internal source interface.</summary>
    internal IVersionedSnapshotSource<TItem> VersionedSource => Volatile.Read(ref _versionedSource) ?? CreateVersionedSource();

    /// <summary>Gets a value indicating whether any secondary index is registered.</summary>
    internal bool HasIndices
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _indexList.Length != 0;
    }

    /// <summary>Gets thread-safe secondary indices associated with the current instance.</summary>
    /// <remarks>Each entry maps a unique index name to its corresponding secondary index. This dictionary
    /// enables efficient retrieval and management of secondary indices in concurrent scenarios.</remarks>
    protected ConcurrentDictionary<string, ISecondaryIndex<TValue>> Indices { get; } = new();

    /// <summary>Gets the array of ReaderWriterLockSlim instances used to synchronize access to shared resources.</summary>
    protected ReaderWriterLockSlim[] Locks => _locks;

    /// <summary>Gets the shard containers used by the base class for generic lifecycle operations.</summary>
    protected abstract IReadOnlyList<IQuad<TItem>> BaseQuads { get; }

    /// <summary>Removes all items from the cache.</summary>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    public void Clear()
    {
        QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
        try
        {
            ThrowIfDisposed();
            for (var i = 0; i < FixedShardCount; i++)
            {
                BaseQuads[i].Clear();
            }

            SetCount(0);
            ClearIndices();
            PublishLocked(CacheAction.Cleared, default);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
        }

        RaisePropertyChanged();
    }

    /// <summary>Releases all resources used by the current instance.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Returns an array containing all elements in the collection.</summary>
    /// <returns>An array of type TItem that contains all elements of the collection. The array is empty if the collection
    /// contains no elements.</returns>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    public TItem[] ToArray()
    {
        ThrowIfDisposed();
        return Count == 0 ? [] : CopyToArray();
    }

    /// <summary>Returns an enumerator that iterates through the collection.</summary>
    /// <returns>An enumerator that can be used to iterate through the collection.</returns>
    public abstract IEnumerator<TItem> GetEnumerator();

    /// <summary>Returns an enumerator that iterates through a collection.</summary>
    /// <returns>An <see cref="IEnumerator"/> object that can be used to iterate through the collection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Gets or initializes the synchronization gate protecting event processor startup.</summary>
    /// <returns>The event startup gate.</returns>
    internal Lock GetOrCreateEventGate()
    {
        var gate = Volatile.Read(ref _eventGate);
        if (gate is not null)
        {
            return gate;
        }

        var newGate = new Lock();
        return Interlocked.CompareExchange(ref _eventGate, newGate, null) ?? newGate;
    }

    /// <summary>Throws when the collection has been disposed.</summary>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            ThrowObjectDisposed();
        }
    }

    /// <summary>Copies every item into a new array while holding all shard read locks.</summary>
    /// <returns>An array holding a consistent snapshot of the collection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TItem[] CopyToArray() => CopyVersioned(out _);

    /// <summary>Copies every item into a new array and reports the version that copy corresponds to.</summary>
    /// <param name="version">The collection version at the moment of the copy.</param>
    /// <returns>An array holding a consistent snapshot of the collection.</returns>
    /// <remarks>Every mutation advances the version while it holds its shard write lock, so a copy taken under all read locks
    /// contains exactly the changes whose notification version is at most <paramref name="version"/>.</remarks>
    internal TItem[] CopyVersioned(out long version)
    {
        QuaternaryShardHelpers.EnterAllReadLocks(_locks);
        try
        {
            ThrowIfDisposed();
            version = Interlocked.Read(ref _version);
            var total = SumShardCounts();
            if (total == 0)
            {
                return [];
            }

            var result = new TItem[total];
            CopyShardsLocked(result);
            return result;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllReadLocks(_locks);
        }
    }

    /// <summary>Copies every shard into <paramref name="destination"/>; call while all shard read locks are held.</summary>
    /// <param name="destination">An array with room for every item.</param>
    internal virtual void CopyShardsLocked(TItem[] destination)
    {
        var offset = 0;
        for (var i = 0; i < FixedShardCount; i++)
        {
            foreach (var item in BaseQuads[i])
            {
                destination[offset] = item;
                offset++;
            }
        }
    }

    /// <summary>Queues a single-item notification and advances the version; call while the shard lock is held.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    /// <param name="previous">The previous item value for updates.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PublishLocked(CacheAction action, TItem? item, TItem? previous = default)
    {
        var version = Interlocked.Increment(ref _version);
        if (!HasChangeObservers())
        {
            return;
        }

        Enqueue(new(action, item, null, -1, -1, previous), version);
    }

    /// <summary>Queues a batch notification that copies <paramref name="items"/>; call while the shard locks are held.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="items">The items to include; they are copied only when someone is listening.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PublishBatchLocked(CacheAction action, ReadOnlySpan<TItem> items)
    {
        var version = Interlocked.Increment(ref _version);
        if (!HasChangeObservers())
        {
            return;
        }

        PublishOwnedBatch(action, items.ToArray(), version);
    }

    /// <summary>Queues a batch notification that takes ownership of <paramref name="items"/>; call while the shard lock is held.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="items">The exactly sized array of items to publish.</param>
    /// <param name="version">The collection version the change produced.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PublishOwnedBatch(CacheAction action, TItem[] items, long version) =>
        Enqueue(new(action, default, new(items, items.Length, ReturnToPool: false)), version);

    /// <summary>Advances the version without queuing anything.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AdvanceVersion() => _ = Interlocked.Increment(ref _version);

    /// <summary>Advances the version and queues an owned batch when someone is listening; call while the shard lock is held.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="items">The buffer holding the items.</param>
    /// <param name="count">The number of valid items in <paramref name="items"/>.</param>
    internal void PublishOwnedBatchLocked(CacheAction action, TItem[] items, int count)
    {
        var version = Interlocked.Increment(ref _version);
        if (HasChangeObservers())
        {
            PublishOwnedBatch(action, count == items.Length ? items : items.AsSpan(0, count).ToArray(), version);
        }
    }

    /// <summary>Advances the version without a payload; call while the shard lock is held.</summary>
    /// <param name="action">The cache action type.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PublishMarkerLocked(CacheAction action) => PublishLocked(action, default);

    /// <summary>Raises the property change events for <see cref="Count"/> and the indexer; call after releasing locks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RaisePropertyChanged()
    {
        var handler = PropertyChanged;
        if (handler is null)
        {
            return;
        }

        handler(this, CountPropertyChangedEventArgs);
        handler(this, ItemArrayPropertyChangedEventArgs);
    }

    /// <summary>Registers an index; call while every shard write lock is held.</summary>
    /// <param name="name">The index name.</param>
    /// <param name="index">The populated index.</param>
    internal void RegisterIndex(string name, ISecondaryIndex<TValue> index)
    {
        Indices[name] = index;
        var values = Indices.Values;
        var snapshot = new ISecondaryIndex<TValue>[values.Count];
        values.CopyTo(snapshot, 0);
        Volatile.Write(ref _indexList, snapshot);
    }

    /// <summary>Notifies every index of an added value without allocating.</summary>
    /// <param name="item">The value that was added.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void IndexAdded(TValue item)
    {
        var indexes = _indexList;
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i].OnAdded(item);
        }
    }

    /// <summary>Notifies every index of a removed value without allocating.</summary>
    /// <param name="item">The value that was removed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void IndexRemoved(TValue item)
    {
        var indexes = _indexList;
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i].OnRemoved(item);
        }
    }

    /// <summary>Clears every registered index.</summary>
    internal void ClearIndices()
    {
        var indexes = _indexList;
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i].Clear();
        }
    }

    /// <summary>Sums the item counts of every shard; call while the shard locks are held.</summary>
    /// <returns>The total number of items stored in the shards.</returns>
    internal int SumShardCounts()
    {
        var quads = BaseQuads;
        var total = 0;
        for (var i = 0; i < FixedShardCount; i++)
        {
            total += quads[i].Count;
        }

        return total;
    }

    /// <summary>Attempts to enqueue a cache event for processing and increments the version counter.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    /// <remarks>Call after releasing the shard locks. Prefer the internal publish methods that run under the lock.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void Emit(CacheAction action, TItem? item) =>
        Emit(action, item, null);

    /// <summary>Attempts to enqueue a cache event for processing and increments the version counter.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    /// <param name="batch">The batch of items, or <see langword="null"/> for a single-item event.</param>
    /// <remarks>Call after releasing the shard locks.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void Emit(CacheAction action, TItem? item, PooledBatch<TItem>? batch)
    {
        var version = Interlocked.Increment(ref _version);
        if (HasChangeObservers())
        {
            Enqueue(new(action, item, batch), version);
        }
        else
        {
            batch?.Dispose();
        }

        RaisePropertyChanged();
    }

    /// <summary>Emits a batch operation using the specified items and count without additional validation or copying.</summary>
    /// <param name="items">The array of items to include in the batch operation. Must contain at least <paramref name="count"/> elements.</param>
    /// <param name="count">The number of items from <paramref name="items"/> to include in the batch operation. Must be greater than or
    /// equal to zero and less than or equal to the length of <paramref name="items"/>.</param>
    /// <remarks>No parameter validation is performed. The items are copied only when someone is listening.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchDirect(TItem[] items, int count)
    {
        PublishBatchLocked(CacheAction.BatchOperation, items.AsSpan(0, count));
        RaisePropertyChanged();
    }

    /// <summary>Emits a batch added notification using the specified items and count without additional validation or copying.</summary>
    /// <param name="items">The array of items to include in the batch operation. Must contain at least <paramref name="count"/> elements.</param>
    /// <param name="count">The number of items from <paramref name="items"/> to include in the batch operation. Must be greater than or
    /// equal to zero and less than or equal to the length of <paramref name="items"/>.</param>
    /// <remarks>No parameter validation is performed. The items are copied only when someone is listening.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchAddedDirect(TItem[] items, int count)
    {
        PublishBatchLocked(CacheAction.BatchAdded, items.AsSpan(0, count));
        RaisePropertyChanged();
    }

    /// <summary>Emits a batch added notification using the specified number of items from the provided list.</summary>
    /// <param name="items">The list of items to include in the batch operation. Items are taken from the start of the list.</param>
    /// <param name="count">The number of items from the list to include in the batch. Must be less than or equal to the number of items in
    /// the list and greater than or equal to zero.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchAddedFromList(IList<TItem> items, int count)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        EmitListBatch(CacheAction.BatchAdded, items, count);
    }

    /// <summary>Raises a batch removed event for the specified items.</summary>
    /// <param name="items">The array of items that have been removed. Only the first <paramref name="count"/> elements are considered.</param>
    /// <param name="count">The number of items to include from the <paramref name="items"/> array. Must be less than or equal to the length
    /// of <paramref name="items"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchRemoved(TItem[] items, int count)
    {
        PublishBatchLocked(CacheAction.BatchRemoved, items.AsSpan(0, count));
        RaisePropertyChanged();
    }

    /// <summary>Emits a batch removed notification using an already-owned array.</summary>
    /// <param name="items">The owned array containing removed items.</param>
    /// <param name="count">The number of valid items in <paramref name="items"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitOwnedBatchRemoved(TItem[] items, int count)
    {
        var version = Interlocked.Increment(ref _version);
        if (HasChangeObservers())
        {
            PublishOwnedBatch(CacheAction.BatchRemoved, count == items.Length ? items : items.AsSpan(0, count).ToArray(), version);
        }

        RaisePropertyChanged();
    }

    /// <summary>Emits a notification that a batch of items has been removed from the list.</summary>
    /// <param name="items">The list containing the items that were removed. The first <paramref name="count"/> elements are considered
    /// removed.</param>
    /// <param name="count">The number of items removed from the list. Must be greater than or equal to 0 and less than or equal to the
    /// number of items in <paramref name="items"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchRemovedFromList(IList<TItem> items, int count)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        EmitListBatch(CacheAction.BatchRemoved, items, count);
    }

    /// <summary>Notifies all registered indices that a new item has been added.</summary>
    /// <param name="item">The item that was added and should be communicated to all indices.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void NotifyIndicesAdded(TValue item) => IndexAdded(item);

    /// <summary>Notifies all registered index listeners that the specified item has been removed.</summary>
    /// <param name="item">The item that was removed and for which index listeners should be notified.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void NotifyIndicesRemoved(TValue item) => IndexRemoved(item);

    /// <summary>Releases the unmanaged resources and optionally releases the managed resources.</summary>
    /// <param name="disposing">true to release both managed and unmanaged resources; false to release only unmanaged resources.</param>
    /// <remarks>Disposal is idempotent and safe to call from several threads. The shards are released under their write locks,
    /// so an operation already running finishes first and later operations throw <see cref="ObjectDisposedException"/>.
    /// The notification stream completes after the notifications already queued are delivered.</remarks>
    protected virtual void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0 || !disposing)
        {
            return;
        }

        QuaternaryShardHelpers.EnterAllWriteLocks(_locks);
        try
        {
            var quads = BaseQuads;
            for (var i = 0; i < FixedShardCount; i++)
            {
                quads[i].Dispose();
            }

            ClearIndices();
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(_locks);
        }

        _ = Volatile.Read(ref _eventChannel)?.Writer.TryComplete();
    }

    /// <summary>Atomically adds the specified delta to the cached item count.</summary>
    /// <param name="value">The count delta to apply.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void AddToCount(int value) => Interlocked.Add(ref _count, value);

    /// <summary>Sets the cached item count to the specified value.</summary>
    /// <param name="value">The new count value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void SetCount(int value) => Volatile.Write(ref _count, value);

    /// <summary>Gets a value indicating whether the collection has observable or INCC subscribers.</summary>
    /// <returns><see langword="true"/> when change notifications need to be materialized; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected bool HasChangeObservers() =>
        Volatile.Read(ref _hasSubscribers) != 0 || Volatile.Read(ref _collectionChanged) is not null;

    /// <summary>Gets the fixed shard count while associating the cached field with the closed item type.</summary>
    /// <typeparam name="T">The item type associated with the closed generic collection.</typeparam>
    /// <returns>The number of collection shards.</returns>
    private static int GetShardCount<T>()
    {
        _ = typeof(T);
        return FixedShardCount;
    }

    /// <summary>Throws the exception for use after disposal.</summary>
    /// <exception cref="ObjectDisposedException">Always thrown.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowObjectDisposed() => throw new ObjectDisposedException(nameof(QuaternaryBase<,>));

    /// <summary>Delivers one queued notification to the stream observers.</summary>
    /// <param name="pipeline">The signal feeding the observers.</param>
    /// <param name="notification">The notification to deliver.</param>
    private static void DeliverToObservers(Signal<CacheNotify<TItem>> pipeline, CacheNotify<TItem> notification)
    {
        try
        {
            pipeline.OnNext(notification);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Observers are wrapped so they cannot throw here; this guards the pipeline itself.
        }
    }

    /// <summary>Adds a collection-changed handler without losing concurrent additions.</summary>
    /// <param name="value">The handler to add.</param>
    private void AddCollectionChangedHandler(NotifyCollectionChangedEventHandler? value)
    {
        if (value is null || IsDisposed)
        {
            return;
        }

        _ = EnsureEventProcessorStarted();
        var current = Volatile.Read(ref _collectionChanged);
        while (true)
        {
            var combined = (NotifyCollectionChangedEventHandler?)Delegate.Combine(current, value);
            var original = Interlocked.CompareExchange(ref _collectionChanged, combined, current);
            if (ReferenceEquals(original, current))
            {
                return;
            }

            current = original;
        }
    }

    /// <summary>Removes a collection-changed handler without losing concurrent changes.</summary>
    /// <param name="value">The handler to remove.</param>
    private void RemoveCollectionChangedHandler(NotifyCollectionChangedEventHandler? value)
    {
        var current = Volatile.Read(ref _collectionChanged);
        while (current is not null)
        {
            var remaining = (NotifyCollectionChangedEventHandler?)Delegate.Remove(current, value);
            var original = Interlocked.CompareExchange(ref _collectionChanged, remaining, current);
            if (ReferenceEquals(original, current))
            {
                return;
            }

            current = original;
        }
    }

    /// <summary>Creates and caches the versioned-source adapter.</summary>
    /// <returns>The adapter.</returns>
    private QuaternaryVersionedSource<TItem, TValue> CreateVersionedSource()
    {
        var created = new QuaternaryVersionedSource<TItem, TValue>(this);
        return Interlocked.CompareExchange(ref _versionedSource, created, null) ?? created;
    }

    /// <summary>Creates and caches the stream observable.</summary>
    /// <returns>The stream observable.</returns>
    private StreamSource CreateStream()
    {
        var created = new StreamSource(this);
        return Interlocked.CompareExchange(ref _stream, created, null) ?? created;
    }

    /// <summary>Subscribes an observer to the notification pipeline.</summary>
    /// <param name="observer">The observer to subscribe.</param>
    /// <returns>A handle that unsubscribes the observer.</returns>
    private IDisposable Subscribe(IObserver<CacheNotify<TItem>> observer)
    {
        ArgumentExceptionHelper.ThrowIfNull(observer);

        if (IsDisposed || !EnsureEventProcessorStarted())
        {
            observer.OnCompleted();
            return Scope.Empty;
        }

        var subscription = new StreamSubscription(this, observer);
        _ = Interlocked.Increment(ref _hasSubscribers);
        try
        {
            subscription.Attach(Volatile.Read(ref _pipeline)!.Subscribe(subscription));
        }
        catch
        {
            subscription.Dispose();
            throw;
        }

        return subscription;
    }

    /// <summary>Queues a notification for the background reader.</summary>
    /// <param name="notification">The notification to queue.</param>
    /// <param name="version">The collection version the change produced.</param>
    private void Enqueue(CacheNotify<TItem> notification, long version)
    {
        var channel = Volatile.Read(ref _eventChannel);
        _ = channel?.Writer.TryWrite(new(notification, version));
    }

    /// <summary>Reads queued notifications until the channel completes, then completes the pipeline.</summary>
    /// <param name="channel">The channel to drain.</param>
    /// <param name="pipeline">The signal feeding the observers.</param>
    /// <returns>A task that completes when the collection is disposed and the queue is drained.</returns>
    private async Task ProcessEventsAsync(Channel<QueuedNotification> channel, Signal<CacheNotify<TItem>> pipeline)
    {
        var reader = channel.Reader;
        while (await reader.WaitToReadAsync(CancellationToken.None).ConfigureAwait(false))
        {
            while (reader.TryRead(out var queued))
            {
                // Observers run synchronously on this reader, so they can read the version of the notification they are handling.
                Volatile.Write(ref _deliveringVersion, queued.Version);
                DeliverToObservers(pipeline, queued.Notification);
                var handler = Volatile.Read(ref _collectionChanged);
                if (handler is not null)
                {
                    InvokeLegacyINCC(handler);
                }
            }
        }

        pipeline.OnCompleted();
        pipeline.Dispose();
    }

    /// <summary>
    /// Raises the CollectionChanged event to notify subscribers of changes to the collection, using legacy
    /// INotifyCollectionChanged semantics.
    /// </summary>
    /// <param name="handler">The handlers to invoke.</param>
    /// <remarks>Every change is reported as a Reset because a sharded collection has no stable item index. The event is
    /// dispatched on the captured synchronization context if available, and a handler that throws does not stop later events.</remarks>
    private void InvokeLegacyINCC(NotifyCollectionChangedEventHandler handler)
    {
        if (_syncContext is null)
        {
            InvokeHandlerSafely(handler);
            return;
        }

        _syncContext.Post(
            static state =>
            {
                var target = (LegacyDispatch)state!;
                target.Owner.InvokeHandlerSafely(target.Handler);
            },
            new LegacyDispatch(this, handler));
    }

    /// <summary>Invokes a collection-changed handler and swallows its exceptions.</summary>
    /// <param name="handler">The handler to invoke.</param>
    private void InvokeHandlerSafely(NotifyCollectionChangedEventHandler handler)
    {
        try
        {
            handler(this, ResetEventArgs);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A faulty handler must not stop later notifications.
        }
    }

    /// <summary>Starts the event processor on first use.</summary>
    /// <returns><see langword="true"/> when the processor is running; <see langword="false"/> when the collection is disposed.</returns>
    private bool EnsureEventProcessorStarted()
    {
        if (Volatile.Read(ref _eventProcessorStarted) != 0)
        {
            return true;
        }

        return StartEventProcessor();
    }

    /// <summary>Creates the channel and pipeline and starts the reader under the startup gate.</summary>
    /// <returns><see langword="true"/> when the processor is running; <see langword="false"/> when the collection is disposed.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool StartEventProcessor()
    {
        var gate = GetOrCreateEventGate();
        lock (gate)
        {
            if (_eventProcessorStarted != 0)
            {
                return true;
            }

            if (IsDisposed)
            {
                return false;
            }

            var channel = Channel.CreateUnbounded<QueuedNotification>(
                new UnboundedChannelOptions { SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
            Signal<CacheNotify<TItem>> pipeline = new();
            Volatile.Write(ref _pipeline, pipeline);
            Volatile.Write(ref _eventChannel, channel);
            Volatile.Write(ref _eventProcessorStarted, 1);
            _ = ProcessEventsAsync(channel, pipeline);
            return true;
        }
    }

    /// <summary>Copies items from a list and publishes them as a batch with the given action.</summary>
    /// <param name="action">The cache action to emit.</param>
    /// <param name="items">The source list containing items to emit.</param>
    /// <param name="count">The number of elements from the start of <paramref name="items"/> to emit.</param>
    private void EmitListBatch(CacheAction action, IList<TItem> items, int count)
    {
        var version = Interlocked.Increment(ref _version);
        if (HasChangeObservers())
        {
            var copy = new TItem[count];
            for (var i = 0; i < count; i++)
            {
                copy[i] = items[i];
            }

            PublishOwnedBatch(action, copy, version);
        }

        RaisePropertyChanged();
    }

    /// <summary>A queued notification together with the collection version its change produced.</summary>
    /// <param name="Notification">The notification.</param>
    /// <param name="Version">The version after the change.</param>
    private readonly record struct QueuedNotification(CacheNotify<TItem> Notification, long Version);

    /// <summary>The observable returned by <see cref="Stream"/>.</summary>
    /// <param name="owner">The collection that publishes the notifications.</param>
    private sealed class StreamSource(QuaternaryBase<TItem, TValue> owner) : IObservable<CacheNotify<TItem>>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IDisposable Subscribe(IObserver<CacheNotify<TItem>> observer) => owner.Subscribe(observer);
    }

    /// <summary>Wraps one observer so its faults and its disposal are accounted for exactly once.</summary>
    private sealed class StreamSubscription : IObserver<CacheNotify<TItem>>, IDisposable
    {
        /// <summary>The collection whose observer count this subscription holds.</summary>
        private readonly QuaternaryBase<TItem, TValue> _owner;

        /// <summary>The observer receiving notifications.</summary>
        private readonly IObserver<CacheNotify<TItem>> _downstream;

        /// <summary>The subscription to the shared pipeline.</summary>
        private IDisposable? _inner;

        /// <summary>Set to one once this subscription is disposed.</summary>
        private int _disposed;

        /// <summary>Initializes a new instance of the <see cref="StreamSubscription"/> class.</summary>
        /// <param name="owner">The collection whose observer count this subscription holds.</param>
        /// <param name="downstream">The observer receiving notifications.</param>
        internal StreamSubscription(QuaternaryBase<TItem, TValue> owner, IObserver<CacheNotify<TItem>> downstream)
        {
            _owner = owner;
            _downstream = downstream;
        }

        /// <inheritdoc/>
        public void OnNext(CacheNotify<TItem> value)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                _downstream.OnNext(value);
            }
            catch (Exception ex)
            {
                Fault(ex);
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => Fault(error);

        /// <inheritdoc/>
        public void OnCompleted()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                _downstream.OnCompleted();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A faulty observer must not affect the others.
            }
            finally
            {
                Dispose();
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            Volatile.Read(ref _inner)?.Dispose();
            _ = Interlocked.Decrement(ref _owner._hasSubscribers);
        }

        /// <summary>Stores the pipeline subscription, disposing it at once if this subscription already ended.</summary>
        /// <param name="inner">The pipeline subscription.</param>
        internal void Attach(IDisposable inner)
        {
            Volatile.Write(ref _inner, inner);
            if (Volatile.Read(ref _disposed) != 0)
            {
                inner.Dispose();
            }
        }

        /// <summary>Ends this subscription and reports the exception to its observer.</summary>
        /// <param name="error">The exception to report.</param>
        private void Fault(Exception error)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            Dispose();
            try
            {
                _downstream.OnError(error);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // The observer already failed; nothing more can be done.
            }
        }
    }

    /// <summary>Carries a legacy handler invocation to the captured synchronization context.</summary>
    /// <param name="Owner">The collection raising the event.</param>
    /// <param name="Handler">The handlers to invoke.</param>
    private sealed record LegacyDispatch(QuaternaryBase<TItem, TValue> Owner, NotifyCollectionChangedEventHandler Handler);
}
