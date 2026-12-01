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
/// <remarks>This class implements partitioning logic using four shards to improve concurrency and scalability for
/// collections that require frequent updates and notifications. It provides observable change tracking via both
/// INotifyCollectionChanged and IObservable patterns, making it suitable for use in UI-bound or reactive scenarios.
/// Derived classes should implement enumeration and may extend synchronization or notification behavior as needed.
/// Thread safety is managed internally using per-shard locks and a background event processing pipeline.</remarks>
[System.Diagnostics.DebuggerDisplay("QuaternaryBase: {Count}")]
public abstract class QuaternaryBase<TItem, TValue> : IReactiveSource<TItem>, INotifyPropertyChanged
    where TItem : notnull
{
    /// <summary>The number of shards used for partitioning.</summary>
    protected static readonly int ShardCount = GetShardCount<TItem>();

    /// <summary>The fixed number of shards used by every closed collection type.</summary>
    private const int FixedShardCount = 4;

    /// <summary>The property name used when the collection indexer changes.</summary>
    private const string ItemArray = "Item[]";

    /// <summary>Cached property-change arguments for <see cref="Count"/>.</summary>
    private static readonly PropertyChangedEventArgs CountPropertyChangedEventArgs = new(nameof(Count));

    /// <summary>Cached property-change arguments for the collection indexer.</summary>
    private static readonly PropertyChangedEventArgs ItemArrayPropertyChangedEventArgs = new(ItemArray);

    /// <summary>The synchronization context captured when this collection was created.</summary>
    private readonly SynchronizationContext? _syncContext;

    /// <summary>The channel used to queue collection notifications.</summary>
    private Channel<CacheNotify<TItem>>? _eventChannel;

    /// <summary>The lazily initialized gate protecting event processor startup.</summary>
    private Lock? _eventGate;

    /// <summary>The signal that publishes queued collection notifications.</summary>
    private Signal<CacheNotify<TItem>>? _pipeline;

    /// <summary>Cancellation source for the event processor.</summary>
    private CancellationTokenSource? _cts;

    /// <summary>The currently registered collection-change handlers.</summary>
    private NotifyCollectionChangedEventHandler? _collectionChanged;

    /// <summary>The current item count.</summary>
    private int _count;

    /// <summary>Indicates whether the event processor has started.</summary>
    private int _eventProcessorStarted;

    /// <summary>The number of active stream subscribers.</summary>
    private int _hasSubscribers;

    /// <summary>The collection version incremented by each emitted change.</summary>
    private long _version;

    /// <summary>Initializes a new instance of the <see cref="QuaternaryBase{TItem, TValue}"/> class.</summary>
    /// <remarks>This constructor captures the current synchronization context, which is typically associated
    /// with the UI thread in WPF or Windows Forms applications. It also initiates a background task to process events
    /// asynchronously. Derived classes can rely on the synchronization context being set for thread-safe operations
    /// that require marshaling to the original context.</remarks>
    protected QuaternaryBase()
    {
        // Capture the current synchronization context (UI thread context in WPF/WinForms)
        _syncContext = SynchronizationContext.Current;
    }

    /// <summary>Occurs when the collection changes.</summary>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            if (value is null)
            {
                return;
            }

            EnsureEventProcessorStarted();
            _collectionChanged += value;
        }

        remove => _collectionChanged -= value;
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
    /// for efficient, low-allocation event delivery.
    /// </remarks>
    public IObservable<CacheNotify<TItem>> Stream => Signal.Create<CacheNotify<TItem>>(observer =>
                                                               {
                                                                   EnsureEventProcessorStarted();
                                                                   _ = Interlocked.Increment(ref _hasSubscribers);
                                                                   var subscription = _pipeline!.Subscribe(observer);
                                                                   return Scope.Create(
                                                                       (Subscription: subscription, Source: this),
                                                                       static state =>
                                                                       {
                                                                           state.Subscription.Dispose();
                                                                           _ = Interlocked.Decrement(ref state.Source._hasSubscribers);
                                                                       });
                                                               });

    /// <summary>Gets a value indicating whether the object has been disposed.</summary>
    public bool IsDisposed { get; private set; }

    /// <summary>Gets the current version number of the collection, which is incremented on each modification.</summary>
    /// <remarks>This property can be used for efficient change detection without acquiring locks.
    /// The version is incremented atomically using <see cref="Interlocked.Increment(ref long)"/>.</remarks>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>Gets thread-safe secondary indices associated with the current instance.</summary>
    /// <remarks>Each entry maps a unique index name to its corresponding secondary index. This dictionary
    /// enables efficient retrieval and management of secondary indices in concurrent scenarios.</remarks>
    protected ConcurrentDictionary<string, ISecondaryIndex<TValue>> Indices { get; } = new();

    /// <summary>Gets the array of ReaderWriterLockSlim instances used to synchronize access to shared resources.</summary>
    protected ReaderWriterLockSlim[] Locks { get; } =
    [
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
        new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion)
    ];

    /// <summary>Gets the shard containers used by the base class for generic lifecycle operations.</summary>
    protected abstract IReadOnlyList<IQuad<TItem>> BaseQuads { get; }

    /// <summary>Removes all items from the cache.</summary>
    public void Clear()
    {
        QuaternaryShardHelpers.EnterAllWriteLocks(Locks);
        try
        {
            for (var i = 0; i < ShardCount; i++)
            {
                BaseQuads[i].Clear();
            }

            SetCount(0);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(Locks);
        }

        // Clear indices outside of locks
        if (!Indices.IsEmpty)
        {
            foreach (var pair in Indices)
            {
                pair.Value.Clear();
            }
        }

        Emit(CacheAction.Cleared, default);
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
    public TItem[] ToArray() =>
        [.. this];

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

    /// <summary>Attempts to enqueue a cache event for processing and increments the version counter.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void Emit(CacheAction action, TItem? item) =>
        Emit(action, item, null);

    /// <summary>Attempts to enqueue a cache event for processing and increments the version counter.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    /// <param name="batch">The batch of items, or <see langword="null"/> for a single-item event.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void Emit(CacheAction action, TItem? item, PooledBatch<TItem>? batch)
    {
        // Increment version atomically for change tracking
        _ = Interlocked.Increment(ref _version);
        OnPropertyChanged(CountPropertyChangedEventArgs);
        OnPropertyChanged(ItemArrayPropertyChangedEventArgs);

        // Fast path: skip channel write if no subscribers and no INCC
        if (!HasChangeObservers())
        {
            batch?.Dispose();
            return;
        }

        EnsureEventProcessorStarted();
        if (_eventChannel!.Writer.TryWrite(new(action, item, batch)))
        {
            return;
        }

        batch?.Dispose();
    }

    /// <summary>Emits a batch operation using the specified items and count without additional validation or copying.</summary>
    /// <param name="items">The array of items to include in the batch operation. Must contain at least <paramref name="count"/> elements.</param>
    /// <param name="count">The number of items from <paramref name="items"/> to include in the batch operation. Must be greater than or
    /// equal to zero and less than or equal to the length of <paramref name="items"/>.</param>
    /// <remarks>This method is intended for scenarios where the caller can guarantee the validity of the
    /// input parameters. No parameter validation is performed. The method may rent temporary arrays from the shared
    /// pool for performance reasons.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchDirect(TItem[] items, int count)
    {
        if (!HasChangeObservers())
        {
            Emit(CacheAction.BatchOperation, default);
            return;
        }

        EmitCopiedBatch(CacheAction.BatchOperation, items, count);
    }

    /// <summary>Emits a batch added notification using the specified items and count without additional validation or copying.</summary>
    /// <param name="items">The array of items to include in the batch operation. Must contain at least <paramref name="count"/> elements.</param>
    /// <param name="count">The number of items from <paramref name="items"/> to include in the batch operation. Must be greater than or
    /// equal to zero and less than or equal to the length of <paramref name="items"/>.</param>
    /// <remarks>This method is intended for scenarios where the caller can guarantee the validity of the
    /// input parameters. No parameter validation is performed. The method may rent temporary arrays from the shared
    /// pool for performance reasons.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchAddedDirect(TItem[] items, int count)
    {
        if (!HasChangeObservers())
        {
            Emit(CacheAction.BatchAdded, default);
            return;
        }

        EmitCopiedBatch(CacheAction.BatchAdded, items, count);
    }

    /// <summary>Emits a batch added notification using the specified number of items from the provided list.</summary>
    /// <param name="items">The list of items to include in the batch operation. Items are taken from the start of the list.</param>
    /// <param name="count">The number of items from the list to include in the batch. Must be less than or equal to the number of items in
    /// the list and greater than or equal to zero.</param>
    /// <remarks>The method copies the specified number of items from the list into a pooled array before
    /// emitting the batch added notification. The caller is responsible for ensuring that the list contains at least the
    /// specified number of items.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchAddedFromList(IList<TItem> items, int count)
    {
        ThrowHelper.ThrowIfNull(items);

        if (!HasChangeObservers())
        {
            Emit(CacheAction.BatchAdded, default);
            return;
        }

        EmitListBatch(CacheAction.BatchAdded, items, count);
    }

    /// <summary>Raises a batch removed event for the specified items.</summary>
    /// <param name="items">The array of items that have been removed. Only the first <paramref name="count"/> elements are considered.</param>
    /// <param name="count">The number of items to include from the <paramref name="items"/> array. Must be less than or equal to the length
    /// of <paramref name="items"/>.</param>
    /// <remarks>This method uses a pooled array to optimize memory usage when emitting the batch removed
    /// event. The caller should ensure that the <paramref name="items"/> array contains at least <paramref
    /// name="count"/> elements.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchRemoved(TItem[] items, int count)
    {
        if (!HasChangeObservers())
        {
            Emit(CacheAction.BatchRemoved, default);
            return;
        }

        EmitCopiedBatch(CacheAction.BatchRemoved, items, count);
    }

    /// <summary>Emits a batch removed notification using an already-owned array.</summary>
    /// <param name="items">The owned array containing removed items.</param>
    /// <param name="count">The number of valid items in <paramref name="items"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitOwnedBatchRemoved(TItem[] items, int count)
    {
        if (!HasChangeObservers())
        {
            Emit(CacheAction.BatchRemoved, default);
            return;
        }

        EmitOwnedBatch(CacheAction.BatchRemoved, items, count);
    }

    /// <summary>Emits a notification that a batch of items has been removed from the list.</summary>
    /// <param name="items">The list containing the items that were removed. The first <paramref name="count"/> elements are considered
    /// removed.</param>
    /// <param name="count">The number of items removed from the list. Must be greater than or equal to 0 and less than or equal to the
    /// number of items in <paramref name="items"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void EmitBatchRemovedFromList(IList<TItem> items, int count)
    {
        ThrowHelper.ThrowIfNull(items);

        if (!HasChangeObservers())
        {
            Emit(CacheAction.BatchRemoved, default);
            return;
        }

        EmitListBatch(CacheAction.BatchRemoved, items, count);
    }

    /// <summary>Notifies all registered indices that a new item has been added.</summary>
    /// <param name="item">The item that was added and should be communicated to all indices.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void NotifyIndicesAdded(TValue item)
    {
        if (Indices.IsEmpty)
        {
            return;
        }

        foreach (var kvp in Indices)
        {
            kvp.Value.OnAdded(item);
        }
    }

    /// <summary>Notifies all registered index listeners that the specified item has been removed.</summary>
    /// <param name="item">The item that was removed and for which index listeners should be notified.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void NotifyIndicesRemoved(TValue item)
    {
        if (Indices.IsEmpty)
        {
            return;
        }

        foreach (var kvp in Indices)
        {
            kvp.Value.OnRemoved(item);
        }
    }

    /// <summary>Releases the unmanaged resources and optionally releases the managed resources.</summary>
    /// <param name="disposing">true to release both managed and unmanaged resources; false to release only unmanaged resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (IsDisposed)
        {
            return;
        }

        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            foreach (var l in Locks)
            {
                l.Dispose();
            }

            _pipeline?.OnCompleted();
            _pipeline?.Dispose();
        }

        IsDisposed = true;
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
        Interlocked.CompareExchange(ref _hasSubscribers, 0, 0) != 0 || _collectionChanged is not null;

    /// <summary>Gets the fixed shard count while associating the cached field with the closed item type.</summary>
    /// <typeparam name="T">The item type associated with the closed generic collection.</typeparam>
    /// <returns>The number of collection shards.</returns>
    private static int GetShardCount<T>()
    {
        _ = typeof(T);
        return FixedShardCount;
    }

    /// <summary>Creates data for the CreateBatch operation.</summary>
    /// <param name="items">The items value.</param>
    /// <param name="count">The count value.</param>
    /// <returns>A pooled batch wrapping a copy of the specified items.</returns>
    private static PooledBatch<TItem> CreateBatch(TItem[] items, int count)
    {
        var batchItems = new TItem[count];
        Array.Copy(items, batchItems, count);
        return new(batchItems, count, ReturnToPool: false);
    }

    /// <summary>Asynchronously processes events from the event channel until cancellation is requested.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <remarks>This method reads events from the internal event channel and processes them through the
    /// pipeline. The operation continues until the associated cancellation token is triggered. If a legacy collection
    /// changed handler is registered, it is invoked for each event.</remarks>
    private async Task ProcessEventsAsync()
    {
        var channel = _eventChannel;
        var pipeline = _pipeline;
        var cts = _cts;
        if (channel is null || pipeline is null || cts is null)
        {
            return;
        }

        var reader = channel.Reader;
        try
        {
            while (await reader.WaitToReadAsync(cts.Token).ConfigureAwait(false))
            {
                while (reader.TryRead(out var evt))
                {
                    pipeline.OnNext(evt);

                    if (_collectionChanged is not null)
                    {
                        InvokeLegacyINCC(evt);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Raises the CollectionChanged event to notify subscribers of changes to the collection, using legacy
    /// INotifyCollectionChanged semantics.
    /// </summary>
    /// <param name="evt">The cache notification event containing information about the collection change to be propagated.</param>
    /// <remarks>This method adapts cache change events to the INotifyCollectionChanged pattern, using the
    /// Reset action for batch or ambiguous operations to ensure correct UI updates, especially in sharded or
    /// partitioned collections. The event is dispatched on the captured synchronization context if available, which is
    /// typically required for UI thread updates.</remarks>
    private void InvokeLegacyINCC(CacheNotify<TItem> evt)
    {
        var handler = _collectionChanged;
        if (handler is null)
        {
            evt.Batch?.Dispose();
            return;
        }

        NotifyCollectionChangedEventArgs args;

        if (evt.Batch is not null)
        {
            // Batch operations use Reset to avoid index issues with sharded collections
            args = new(NotifyCollectionChangedAction.Reset);
            evt.Batch.Dispose();
        }
        else
        {
            var action = evt.Action switch
            {
                CacheAction.Added => NotifyCollectionChangedAction.Add,
                CacheAction.Removed => NotifyCollectionChangedAction.Remove,
                CacheAction.Cleared => NotifyCollectionChangedAction.Reset,
                _ => NotifyCollectionChangedAction.Reset
            };

            // For Add/Remove with single items, we can't provide index in sharded collection
            // Use Reset for safety to ensure UI updates correctly
            args = action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove ? new(NotifyCollectionChangedAction.Reset) : new(action);
        }

        // Dispatch to the captured synchronization context (UI thread)
        if (_syncContext is not null)
        {
            _syncContext.Post(_ => handler.Invoke(this, args), null);
        }
        else
        {
            // Fallback: invoke directly if no sync context was captured
            handler.Invoke(this, args);
        }
    }

    /// <summary>Handles property change notifications.</summary>
    /// <param name="args">The args value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnPropertyChanged(PropertyChangedEventArgs args) =>
        PropertyChanged?.Invoke(this, args);

    /// <summary>Ensures state for the EnsureEventProcessorStarted operation.</summary>
    private void EnsureEventProcessorStarted()
    {
        if (Volatile.Read(ref _eventProcessorStarted) != 0)
        {
            return;
        }

        var gate = GetOrCreateEventGate();
        lock (gate)
        {
            if (_eventProcessorStarted != 0)
            {
                return;
            }

            _eventChannel = Channel.CreateUnbounded<CacheNotify<TItem>>(
                new UnboundedChannelOptions { SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
            _pipeline = new();
            _cts = new();
            Volatile.Write(ref _eventProcessorStarted, 1);
            _ = Task.Factory.StartNew(ProcessEventsAsync, _cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
    }

    /// <summary>Creates a pooled batch copy and transfers ownership to <see cref="Emit(CacheAction, TItem?, PooledBatch{TItem}?)"/>.</summary>
    /// <param name="action">The cache action to emit.</param>
    /// <param name="items">The source items to copy into a pooled batch.</param>
    /// <param name="count">The number of elements to copy.</param>
    private void EmitCopiedBatch(CacheAction action, TItem[] items, int count)
    {
        var batch = (PooledBatch<TItem>?)CreateBatch(items, count);
        try
        {
            Emit(action, default, batch);
            batch = null;
        }
        finally
        {
            batch?.Dispose();
        }
    }

    /// <summary>Wraps an already-owned array in a batch and transfers ownership to <see cref="Emit(CacheAction, TItem?, PooledBatch{TItem}?)"/>.</summary>
    /// <param name="action">The cache action to emit.</param>
    /// <param name="items">The owned items array.</param>
    /// <param name="count">The number of valid elements in <paramref name="items"/>.</param>
    private void EmitOwnedBatch(CacheAction action, TItem[] items, int count)
    {
        PooledBatch<TItem>? batch = new(items, count, ReturnToPool: false);
        try
        {
            Emit(action, default, batch);
            batch = null;
        }
        finally
        {
            batch?.Dispose();
        }
    }

    /// <summary>Copies items from a list into a batch and emits the specified batch notification.</summary>
    /// <param name="action">The cache action to emit.</param>
    /// <param name="items">The source list containing items to emit.</param>
    /// <param name="count">The number of elements from the start of <paramref name="items"/> to emit.</param>
    private void EmitListBatch(CacheAction action, IList<TItem> items, int count)
    {
        var copy = new TItem[count];
        for (var i = 0; i < count; i++)
        {
            copy[i] = items[i];
        }

        EmitOwnedBatch(action, copy, count);
    }
}
