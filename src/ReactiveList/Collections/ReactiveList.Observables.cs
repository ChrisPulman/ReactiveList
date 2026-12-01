// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <content>The observable views of the list, which are created on first use.</content>
public partial class ReactiveList<T>
{
    /// <summary>The lazily created stream of added items.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _addedObservable;

    /// <summary>The lazily created stream of changed items.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _changedObservable;

    /// <summary>The lazily created stream of removed items.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _removedObservable;

    /// <summary>The lazily created observable over <see cref="CurrentItems"/>.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _currentObservable;

    /// <summary>The lazily created signal holding the latest snapshot.</summary>
    [NonSerialized]
    private BehaviorSignal<IEnumerable<T>>? _currentItems;

    /// <summary>Whether the latest snapshot in <see cref="_currentItems"/> may be older than the list.</summary>
    [NonSerialized]
    private bool _currentStale;

    /// <summary>The lazily created signal that publishes cache notifications.</summary>
    [NonSerialized]
    private Signal<CacheNotify<T>>? _streamPipeline;

    /// <summary>The lazily created observable over <see cref="_streamPipeline"/>.</summary>
    [NonSerialized]
    private IObservable<CacheNotify<T>>? _streamObservable;

    /// <summary>The lazily created mirror of the contents.</summary>
    [NonSerialized]
    private RangeObservableCollection<T>? _itemsMirror;

    /// <summary>The lazily created mirror of the added history.</summary>
    [NonSerialized]
    private RangeObservableCollection<T>? _addedMirror;

    /// <summary>The lazily created mirror of the changed history.</summary>
    [NonSerialized]
    private RangeObservableCollection<T>? _changedMirror;

    /// <summary>The lazily created mirror of the removed history.</summary>
    [NonSerialized]
    private RangeObservableCollection<T>? _removedMirror;

    /// <summary>The public read-only view of the contents.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _items;

    /// <summary>The public read-only view of the added history.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _itemsAdded;

    /// <summary>The public read-only view of the changed history.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _itemsChanged;

    /// <summary>The public read-only view of the removed history.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _itemsRemoved;

    /// <summary>Identifies one of the change-history collections.</summary>
    private enum HistoryKind
    {
        /// <summary>The items added by the last change.</summary>
        Added = 0,

        /// <summary>The items removed by the last change.</summary>
        Removed = 1,

        /// <summary>The items changed by the last change.</summary>
        Changed = 2,
    }

    /// <summary>Gets the added during the last change as an Observable.</summary>
    /// <value>The added.</value>
    public IObservable<IEnumerable<T>> Added => Volatile.Read(ref _addedObservable) ?? CreateAdded();

    /// <summary>Gets the changed during the last change as an Observable.</summary>
    /// <value>The changed.</value>
    public IObservable<IEnumerable<T>> Changed => Volatile.Read(ref _changedObservable) ?? CreateChanged();

    /// <summary>Gets the current items as an observable that replays the latest snapshot to new subscribers.</summary>
    /// <value>The current items.</value>
    public IObservable<IEnumerable<T>> CurrentItems => Volatile.Read(ref _currentObservable) ?? CreateCurrentObservable();

    /// <summary>Gets the removed items during the last change as an Observable.</summary>
    /// <value>The removed.</value>
    public IObservable<IEnumerable<T>> Removed => Volatile.Read(ref _removedObservable) ?? CreateRemoved();

    /// <summary>Gets a read-only observable mirror of the items.</summary>
    /// <value>The items.</value>
    /// <remarks>The mirror is created on first use and is updated from then on, in notification order.</remarks>
    public ReadOnlyObservableCollection<T> Items => Volatile.Read(ref _items) ?? CreateItems();

    /// <summary>Gets the items added during the last change.</summary>
    /// <value>The items added.</value>
    public ReadOnlyObservableCollection<T> ItemsAdded => Volatile.Read(ref _itemsAdded) ?? CreateItemsAdded();

    /// <summary>Gets the items changed during the last change.</summary>
    /// <value>The items changed.</value>
    public ReadOnlyObservableCollection<T> ItemsChanged => Volatile.Read(ref _itemsChanged) ?? CreateItemsChanged();

    /// <summary>Gets the items removed during the last change.</summary>
    /// <value>The items removed.</value>
    public ReadOnlyObservableCollection<T> ItemsRemoved => Volatile.Read(ref _itemsRemoved) ?? CreateItemsRemoved();

    /// <summary>Gets an observable sequence that emits cache change notifications as they occur.</summary>
    /// <remarks>
    /// This is the primary observable for change notifications. It provides all change information
    /// including single item changes and batch operations. Notifications are delivered one at a time, in the order the
    /// changes were committed. Batch notifications share an immutable array and need no disposal.
    /// </remarks>
    public IObservable<CacheNotify<T>> Stream => Volatile.Read(ref _streamObservable) ?? CreateStreamObservable();

    /// <summary>Subscribes the specified observer to the CurrentItems.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>An IDisposable to release the subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IDisposable Subscribe(IObserver<IEnumerable<T>> observer)
    {
        ArgumentExceptionHelper.ThrowIfNull(observer);

        var subscription = EnsureCurrentSignal().Subscribe(observer);
        RefreshCurrentIfStale();
        return subscription;
    }

    /// <summary>Extracts items from a cache notification.</summary>
    /// <param name="notification">The cache notification.</param>
    /// <returns>The items from the notification.</returns>
    private static T[] GetItemsFromNotification(CacheNotify<T> notification)
    {
        var batch = notification.Batch;
        if (batch is null)
        {
            return notification.Item is not null ? [notification.Item] : [];
        }

        if (!batch.ReturnToPool && batch.Count == batch.Items.Length)
        {
            return batch.Items;
        }

        var result = new T[batch.Count];
        Array.Copy(batch.Items, result, batch.Count);
        return result;
    }

    /// <summary>Gets the items a change contributes to the added history.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The items.</returns>
    private static T[] AddedItems(in ListChange<T> change) => change.Kind switch
    {
        ListChangeKind.Added => [change.Item!],
        ListChangeKind.AddedRange or ListChangeKind.Replaced or ListChangeKind.Edited or ListChangeKind.Deferred => change.Added ?? [],
        _ => []
    };

    /// <summary>Gets the items a change contributes to the removed history.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The items.</returns>
    private static T[] RemovedItems(in ListChange<T> change) => change.Kind switch
    {
        ListChangeKind.Removed => [change.Item!],
        ListChangeKind.RemovedRange or ListChangeKind.Cleared or ListChangeKind.Replaced or ListChangeKind.Edited or ListChangeKind.Deferred => change.Removed ?? [],
        _ => []
    };

    /// <summary>Gets the items a change contributes to the changed history.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The items.</returns>
    private static T[] ChangedItems(in ListChange<T> change) => change.Kind switch
    {
        ListChangeKind.Added or ListChangeKind.Removed or ListChangeKind.Updated or ListChangeKind.Moved => [change.Item!],
        ListChangeKind.Edited or ListChangeKind.Deferred => [.. change.Added ?? [], .. change.Removed ?? []],
        _ => RangeChangedItems(in change)
    };

    /// <summary>Gets the items a range change contributes to the changed history.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The items.</returns>
    private static T[] RangeChangedItems(in ListChange<T> change) => change.Kind switch
    {
        ListChangeKind.AddedRange => change.Added ?? [],
        ListChangeKind.RemovedRange or ListChangeKind.Cleared or ListChangeKind.Replaced => change.Removed ?? [],
        _ => []
    };

    /// <summary>Replaces the contents of a history mirror unless it does not exist or already reflects the change.</summary>
    /// <param name="mirror">The mirror, if it was created.</param>
    /// <param name="change">The change.</param>
    /// <param name="kind">Which history the mirror shows.</param>
    /// <remarks>The history items are only gathered once a mirror needs them, so a list without mirrors allocates nothing here.</remarks>
    private static void SetHistory(RangeObservableCollection<T>? mirror, in ListChange<T> change, HistoryKind kind)
    {
        if (mirror is null || change.Sequence <= mirror.AppliedSequence)
        {
            return;
        }

        mirror.AppliedSequence = change.Sequence;
        mirror.ReplaceAll(HistoryItems(in change, kind));
    }

    /// <summary>Gets the items a change contributes to a history.</summary>
    /// <param name="change">The change.</param>
    /// <param name="kind">Which history is wanted.</param>
    /// <returns>The items.</returns>
    private static T[] HistoryItems(in ListChange<T> change, HistoryKind kind) => kind switch
    {
        HistoryKind.Added => AddedItems(in change),
        HistoryKind.Removed => RemovedItems(in change),
        _ => ChangedItems(in change)
    };

    /// <summary>Applies a change to the items mirror unless it already reflects the change.</summary>
    /// <param name="mirror">The mirror.</param>
    /// <param name="change">The change.</param>
    private static void ApplyToItems(RangeObservableCollection<T> mirror, in ListChange<T> change)
    {
        if (change.Sequence <= mirror.AppliedSequence)
        {
            return;
        }

        mirror.AppliedSequence = change.Sequence;
        switch (change.Kind)
        {
            case ListChangeKind.Added:
            {
                mirror.Insert(change.Index, change.Item!);
                break;
            }

            case ListChangeKind.Removed:
            {
                mirror.RemoveAt(change.Index);
                break;
            }

            case ListChangeKind.Updated:
            {
                mirror[change.Index] = change.Item!;
                break;
            }

            case ListChangeKind.Moved:
            {
                mirror.Move(change.PreviousIndex, change.Index);
                break;
            }

            default:
            {
                ApplyRangeToItems(mirror, in change);
                break;
            }
        }
    }

    /// <summary>Applies a range, clear or whole-list change to the items mirror.</summary>
    /// <param name="mirror">The mirror.</param>
    /// <param name="change">The change.</param>
    private static void ApplyRangeToItems(RangeObservableCollection<T> mirror, in ListChange<T> change)
    {
        switch (change.Kind)
        {
            case ListChangeKind.AddedRange:
            {
                mirror.InsertRange(change.Index, change.Added!);
                break;
            }

            case ListChangeKind.RemovedRange when change.Index >= 0:
            {
                mirror.RemoveRange(change.Index, change.Removed!.Length);
                break;
            }

            case ListChangeKind.RemovedRange or ListChangeKind.Replaced or ListChangeKind.Edited or ListChangeKind.Deferred:
            {
                mirror.ReplaceAll(change.Snapshot!);
                break;
            }

            case ListChangeKind.Cleared or ListChangeKind.ClearedSilent:
            {
                mirror.ClearIfNotEmpty();
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Emits the batch notifications of a change.</summary>
    /// <param name="pipeline">The stream signal.</param>
    /// <param name="change">The change.</param>
    private static void EmitStreamBatches(Signal<CacheNotify<T>> pipeline, in ListChange<T> change)
    {
        switch (change.Kind)
        {
            case ListChangeKind.AddedRange:
            {
                EmitBatch(pipeline, CacheAction.BatchAdded, change.Added!, change.Index);
                break;
            }

            case ListChangeKind.RemovedRange:
            {
                EmitBatch(pipeline, CacheAction.BatchRemoved, change.Removed!, change.Index);
                break;
            }

            case ListChangeKind.Cleared:
            {
                EmitBatch(pipeline, CacheAction.Cleared, change.Removed!, -1);
                break;
            }

            case ListChangeKind.Replaced:
            {
                EmitRewrite(pipeline, change.Removed!, change.Added!);
                break;
            }

            case ListChangeKind.Edited when change.Before is not null && change.Snapshot is not null:
            {
                EmitRewrite(pipeline, change.Before, change.Snapshot);
                break;
            }

            case ListChangeKind.Deferred when change.Snapshot is { } snapshot:
            {
                pipeline.OnNext(new(CacheAction.Reset, default, new(snapshot, snapshot.Length, ReturnToPool: false)));
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Emits a change that rewrites the whole contents as a clear followed by one batch with every new item.</summary>
    /// <param name="pipeline">The stream signal.</param>
    /// <param name="before">The contents before the change.</param>
    /// <param name="after">The contents after the change.</param>
    /// <remarks>
    /// Applying these two notifications to any earlier copy of the list, or to a copy that already includes the change, gives the
    /// new contents in the new order, so replaying the stream from any snapshot ends equal to the list.
    /// </remarks>
    private static void EmitRewrite(Signal<CacheNotify<T>> pipeline, T[] before, T[] after)
    {
        // The clear is sent even when nothing was removed, so applying the pair to a copy that already holds the new contents still ends equal.
        pipeline.OnNext(new(CacheAction.Cleared, default, new PooledBatch<T>(before, before.Length, ReturnToPool: false), -1));
        EmitBatch(pipeline, CacheAction.BatchAdded, after, 0);
    }

    /// <summary>Emits one batch notification over an immutable array, skipping empty batches.</summary>
    /// <param name="pipeline">The stream signal.</param>
    /// <param name="action">The batch action.</param>
    /// <param name="items">The items, which are shared and never modified.</param>
    /// <param name="index">The start index, or -1.</param>
    private static void EmitBatch(Signal<CacheNotify<T>> pipeline, CacheAction action, T[] items, int index)
    {
        if (items.Length == 0)
        {
            return;
        }

        pipeline.OnNext(new(action, default, new PooledBatch<T>(items, items.Length, ReturnToPool: false), index));
    }

    /// <summary>Updates every mirror that exists with a change.</summary>
    /// <param name="change">The change.</param>
    private void ApplyMirrors(in ListChange<T> change)
    {
        var items = Volatile.Read(ref _itemsMirror);
        if (items is not null)
        {
            ApplyToItems(items, in change);
        }

        if (change.AffectsAddedAndRemoved)
        {
            SetHistory(Volatile.Read(ref _addedMirror), in change, HistoryKind.Added);
            SetHistory(Volatile.Read(ref _removedMirror), in change, HistoryKind.Removed);
        }

        if (change.AffectsChanged)
        {
            SetHistory(Volatile.Read(ref _changedMirror), in change, HistoryKind.Changed);
        }
    }

    /// <summary>Emits a change to <see cref="Stream"/> when it has observers.</summary>
    /// <param name="change">The change.</param>
    private void EmitStream(in ListChange<T> change)
    {
        var pipeline = Volatile.Read(ref _streamPipeline);
        if (pipeline is null || !pipeline.HasObservers)
        {
            return;
        }

        switch (change.Kind)
        {
            case ListChangeKind.Added:
            {
                pipeline.OnNext(new(CacheAction.Added, change.Item, null, change.Index));
                break;
            }

            case ListChangeKind.Removed:
            {
                pipeline.OnNext(new(CacheAction.Removed, change.Item, null, change.Index));
                break;
            }

            case ListChangeKind.Updated:
            {
                pipeline.OnNext(new(CacheAction.Updated, change.Item, null, change.Index, change.Index, change.Previous));
                break;
            }

            case ListChangeKind.Moved:
            {
                pipeline.OnNext(new(CacheAction.Moved, change.Item, null, change.Index, change.PreviousIndex));
                break;
            }

            default:
            {
                EmitStreamBatches(pipeline, in change);
                break;
            }
        }
    }

    /// <summary>Creates the added-items observable.</summary>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IObservable<IEnumerable<T>> CreateAdded()
    {
        IObservable<IEnumerable<T>> created = Stream
            .Keep(static n => n.Action is CacheAction.Added or CacheAction.BatchAdded)
            .Map(GetItemsFromNotification);
        return Interlocked.CompareExchange(ref _addedObservable, created, null) ?? created;
    }

    /// <summary>Creates the changed-items observable.</summary>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IObservable<IEnumerable<T>> CreateChanged()
    {
        IObservable<IEnumerable<T>> created = Stream.Map(GetItemsFromNotification);
        return Interlocked.CompareExchange(ref _changedObservable, created, null) ?? created;
    }

    /// <summary>Creates the removed-items observable.</summary>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IObservable<IEnumerable<T>> CreateRemoved()
    {
        IObservable<IEnumerable<T>> created = Stream
            .Keep(static n => n.Action is CacheAction.Removed or CacheAction.BatchRemoved or CacheAction.Cleared)
            .Map(GetItemsFromNotification);
        return Interlocked.CompareExchange(ref _removedObservable, created, null) ?? created;
    }

    /// <summary>Creates the observable that replays the current items.</summary>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IObservable<IEnumerable<T>> CreateCurrentObservable()
    {
        var created = new CurrentItemsObservable(this);
        return Interlocked.CompareExchange(ref _currentObservable, created, null) ?? created;
    }

    /// <summary>Creates the stream observable, and the signal behind it when needed.</summary>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IObservable<CacheNotify<T>> CreateStreamObservable()
    {
        var created = EnsureStreamPipeline().AsObservable();
        return Interlocked.CompareExchange(ref _streamObservable, created, null) ?? created;
    }

    /// <summary>Gets the stream signal, creating it on first use.</summary>
    /// <returns>The signal.</returns>
    private Signal<CacheNotify<T>> EnsureStreamPipeline()
    {
        var existing = Volatile.Read(ref _streamPipeline);
        if (existing is not null)
        {
            return existing;
        }

        var created = new Signal<CacheNotify<T>>();
        existing = Interlocked.CompareExchange(ref _streamPipeline, created, null);
        if (existing is not null)
        {
            created.Dispose();
            return existing;
        }

        if (Volatile.Read(ref _disposed) != 0)
        {
            created.OnCompleted();
            created.Dispose();
        }

        return created;
    }

    /// <summary>Creates the items mirror and its read-only view.</summary>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ReadOnlyObservableCollection<T> CreateItems()
    {
        RangeObservableCollection<T> mirror;
        lock (SynchronizationLock)
        {
            mirror = Volatile.Read(ref _itemsMirror) ?? new RangeObservableCollection<T>(_internalList) { AppliedSequence = _version };
            Volatile.Write(ref _itemsMirror, mirror);
        }

        var created = new ReadOnlyObservableCollection<T>(mirror);
        return Interlocked.CompareExchange(ref _items, created, null) ?? created;
    }

    /// <summary>Creates the added-history view.</summary>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ReadOnlyObservableCollection<T> CreateItemsAdded()
    {
        var created = new ReadOnlyObservableCollection<T>(EnsureHistoryMirror(ref _addedMirror, HistoryKind.Added));
        return Interlocked.CompareExchange(ref _itemsAdded, created, null) ?? created;
    }

    /// <summary>Creates the changed-history view.</summary>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ReadOnlyObservableCollection<T> CreateItemsChanged()
    {
        var created = new ReadOnlyObservableCollection<T>(EnsureHistoryMirror(ref _changedMirror, HistoryKind.Changed));
        return Interlocked.CompareExchange(ref _itemsChanged, created, null) ?? created;
    }

    /// <summary>Creates the removed-history view.</summary>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ReadOnlyObservableCollection<T> CreateItemsRemoved()
    {
        var created = new ReadOnlyObservableCollection<T>(EnsureHistoryMirror(ref _removedMirror, HistoryKind.Removed));
        return Interlocked.CompareExchange(ref _itemsRemoved, created, null) ?? created;
    }

    /// <summary>Creates a history mirror from the last recorded change.</summary>
    /// <param name="field">The field that holds the mirror.</param>
    /// <param name="kind">Which history the mirror shows.</param>
    /// <returns>The mirror.</returns>
    private RangeObservableCollection<T> EnsureHistoryMirror(ref RangeObservableCollection<T>? field, HistoryKind kind)
    {
        lock (SynchronizationLock)
        {
            var mirror = Volatile.Read(ref field);
            if (mirror is not null)
            {
                return mirror;
            }

            mirror = new() { AppliedSequence = _version };
            mirror.ReplaceAll(kind == HistoryKind.Changed
                ? ChangedItems(in _historyChanged)
                : HistoryItems(in _historyAddedRemoved, kind));
            Volatile.Write(ref field, mirror);
            return mirror;
        }
    }

    /// <summary>Gets the current-items signal, creating it from a snapshot on first use.</summary>
    /// <returns>The signal.</returns>
    private BehaviorSignal<IEnumerable<T>> EnsureCurrentSignal()
    {
        var existing = Volatile.Read(ref _currentItems);
        if (existing is not null)
        {
            return existing;
        }

        lock (SynchronizationLock)
        {
            existing = Volatile.Read(ref _currentItems);
            if (existing is not null)
            {
                return existing;
            }

            existing = new(SnapshotLocked());
            if (Volatile.Read(ref _disposed) != 0)
            {
                existing.OnCompleted();
            }

            Volatile.Write(ref _currentStale, false);
            Volatile.Write(ref _currentItems, existing);
            return existing;
        }
    }

    /// <summary>Queues a fresh snapshot for the current-items signal when mutations happened while nobody listened.</summary>
    private void RefreshCurrentIfStale()
    {
        if (!Volatile.Read(ref _currentStale))
        {
            return;
        }

        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            if (!_currentStale)
            {
                return;
            }

            _currentStale = false;
            change = new(ListChangeKind.Refresh, _version, default, default, null, null, -1, -1, SnapshotLocked());
            owner = BeginDrainOrQueue(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <summary>Exposes the current items as an observable that creates its signal on first subscription.</summary>
    /// <param name="owner">The list.</param>
    private sealed class CurrentItemsObservable(ReactiveList<T> owner) : IObservable<IEnumerable<T>>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IDisposable Subscribe(IObserver<IEnumerable<T>> observer) => owner.Subscribe(observer);
    }
}
