// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <content>Commit, queueing and delivery of change notifications.</content>
public partial class ReactiveList<T>
{
    /// <summary>The property name used for indexed item notifications.</summary>
    private const string ItemArray = "Item[]";

    /// <summary>The number of locked indexer reads without a mutation after which a snapshot is built for lock-free reads.</summary>
    private const int SnapshotAfterReads = 3;

    /// <summary>The delivery-state bit that is set while a thread delivers notifications.</summary>
    private const int DrainingBit = 1;

    /// <summary>The amount a queued change adds to the delivery state.</summary>
    private const int QueuedStep = 2;

    /// <summary>The cached property-change arguments for count updates.</summary>
    private static readonly PropertyChangedEventArgs CountPropertyChangedEventArgs = new(nameof(Count));

    /// <summary>The cached property-change arguments for indexed item updates.</summary>
    private static readonly PropertyChangedEventArgs ItemArrayPropertyChangedEventArgs = new(ItemArray);

    /// <summary>The cached collection-reset event arguments.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetCollectionChangedEventArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>The synchronization primitive recreated lazily after deserialization.</summary>
    [NonSerialized]
    private Lock? _lock = new();

    /// <summary>The changes committed while another thread was delivering; guarded by the list lock.</summary>
    [NonSerialized]
    private Queue<ListChange<T>>? _pending;

    /// <summary>The immutable copy of the contents shared by enumeration and spans until the next mutation; guarded by the list lock.</summary>
    [NonSerialized]
    private T[]? _snapshot;

    /// <summary>The number of locked indexer reads since the last mutation; guarded by the list lock.</summary>
    [NonSerialized]
    private int _readsSinceMutation;

    /// <summary>The last change that replaced the added and removed history; guarded by the list lock.</summary>
    [NonSerialized]
    private ListHistory<T> _historyAddedRemoved;

    /// <summary>The last change that replaced the changed history; guarded by the list lock.</summary>
    [NonSerialized]
    private ListHistory<T> _historyChanged;

    /// <summary>The monotonically increasing collection version.</summary>
    [NonSerialized]
    private long _version;

    /// <summary>The item count, readable without the lock.</summary>
    [NonSerialized]
    private int _count;

    /// <summary>Non-zero once the list has been disposed.</summary>
    [NonSerialized]
    private int _disposed;

    /// <summary>
    /// The delivery state: <see cref="DrainingBit"/> is set while a thread delivers, and every change queued behind it adds
    /// <see cref="QueuedStep"/>. Publishers change it under the list lock; the delivering thread releases ownership without the lock.
    /// </summary>
    [NonSerialized]
    private int _drainState;

    /// <summary>Whether a user callback is running under the list lock; guarded by the list lock.</summary>
    [NonSerialized]
    private bool _inCallback;

    /// <summary>Gets the stable synchronization primitive, creating it once when deserialization left it unset.</summary>
    private Lock SynchronizationLock => _lock ?? LazyInitializer.EnsureInitialized(ref _lock)!;

    /// <summary>Creates the collection-changed arguments for a change.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The arguments, or <see langword="null"/> when the change is not announced through this event.</returns>
    private static NotifyCollectionChangedEventArgs? CreateCollectionChangedArgs(in ListChange<T> change) => change.Kind switch
    {
        ListChangeKind.Added => new(NotifyCollectionChangedAction.Add, change.Item, change.Index),
        ListChangeKind.Removed => new(NotifyCollectionChangedAction.Remove, change.Item, change.Index),
        ListChangeKind.Updated => new(NotifyCollectionChangedAction.Replace, change.Item, change.Previous, change.Index),
        ListChangeKind.Moved => new(NotifyCollectionChangedAction.Move, change.Item, change.Index, change.PreviousIndex),
        ListChangeKind.AddedRange or ListChangeKind.RemovedRange or ListChangeKind.Cleared or ListChangeKind.Edited or ListChangeKind.Deferred => ResetCollectionChangedEventArgs,
        ListChangeKind.Replaced when change.Added!.Length > 0 || change.Removed!.Length > 0 => ResetCollectionChangedEventArgs,
        _ => null
    };

    /// <summary>Completes and disposes a stream signal that may already have been completed by a subscriber that raced disposal.</summary>
    /// <typeparam name="TMessage">The notification type.</typeparam>
    /// <param name="signal">The signal, if it was created.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private static void CompleteAndDispose<TMessage>(Signal<TMessage>? signal, ref Exception? failure)
    {
        if (signal is null)
        {
            return;
        }

        try
        {
            signal.OnCompleted();
        }
        catch (ObjectDisposedException)
        {
            // A subscriber that arrived while disposal began created this signal after the disposed flag was set, and completed and disposed it already.
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
        finally
        {
            signal.Dispose();
        }
    }

    /// <summary>Handles post-deserialization processing to restore the state that is not serialized.</summary>
    /// <param name="context">The streaming context for the deserialization operation.</param>
    [OnDeserialized]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnDeserialized(StreamingContext context) => InitializeRuntimeState();

    /// <summary>Initializes fields that are not serialized during deserialization or object construction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void InitializeRuntimeState() => Volatile.Write(ref _count, _internalList.Count);

    /// <summary>Rejects mutations of a disposed list and mutations from inside a lock-held callback.</summary>
    private void EnterMutation()
    {
        if (Volatile.Read(ref _disposed) == 0 && !_inCallback)
        {
            return;
        }

        ThrowMutationRejected();
    }

    /// <summary>Throws the exception for a mutation that is not allowed right now.</summary>
    /// <exception cref="ObjectDisposedException">Thrown when the list is disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when called from a callback that runs under the list lock.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowMutationRejected()
    {
        ObjectDisposedExceptionHelper.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        throw new InvalidOperationException("The list cannot be modified from inside its own Edit action or RemoveMany predicate.");
    }

    /// <summary>Gets the shared immutable copy of the contents, creating it when a mutation invalidated it.</summary>
    /// <returns>The snapshot; callers must not modify it.</returns>
    private T[] SnapshotLocked()
    {
        var snapshot = _snapshot;
        if (snapshot is not null)
        {
            return snapshot;
        }

        snapshot = _internalList.Count == 0 ? [] : _internalList.ToArray();
        Volatile.Write(ref _snapshot, snapshot);
        return snapshot;
    }

    /// <summary>Publishes the new count and version after a mutation.</summary>
    /// <returns>The new version.</returns>
    private long Touch()
    {
        Volatile.Write(ref _snapshot, null);
        _readsSinceMutation = 0;
        Volatile.Write(ref _count, _internalList.Count);
        var version = _version + 1;
        Volatile.Write(ref _version, version);
        return version;
    }

    /// <summary>Gets the contents after a change when an items mirror needs them to apply a reset.</summary>
    /// <returns>The snapshot, or <see langword="null"/> when there is no mirror.</returns>
    private T[]? MirrorSnapshot() => _deferralDepth != 0 || Volatile.Read(ref _itemsMirror) is null ? null : SnapshotLocked();

    /// <summary>Describes an added item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="index">The index.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateAdded(T item, int index) => new(ListChangeKind.Added, Touch(), item, default, null, null, index, -1, null);

    /// <summary>Describes added items.</summary>
    /// <param name="items">The items, which the list owns.</param>
    /// <param name="index">The index of the first item.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateAddedRange(T[] items, int index) => new(ListChangeKind.AddedRange, Touch(), default, default, items, null, index, -1, null);

    /// <summary>Describes a removed item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="index">The index it had.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateRemoved(T item, int index) => new(ListChangeKind.Removed, Touch(), item, default, null, null, index, -1, null);

    /// <summary>Describes removed items.</summary>
    /// <param name="items">The items, which the list owns.</param>
    /// <param name="index">The index of the first item, or -1 when they were not contiguous.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateRemovedRange(T[] items, int index) =>
        new(ListChangeKind.RemovedRange, Touch(), default, default, null, items, index, -1, index < 0 ? MirrorSnapshot() : null);

    /// <summary>Describes a clear.</summary>
    /// <param name="removed">The items that were removed.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateCleared(T[] removed) => new(ListChangeKind.Cleared, Touch(), default, default, null, removed, -1, -1, null);

    /// <summary>Describes a clear that does not notify observers.</summary>
    /// <returns>The change.</returns>
    private ListChange<T> CreateClearedSilent() => new(ListChangeKind.ClearedSilent, Touch(), default, default, null, null, -1, -1, null);

    /// <summary>Describes clearing an empty list.</summary>
    /// <returns>The change.</returns>
    private ListChange<T> CreateHistoryReset() => new(ListChangeKind.HistoryReset, Touch(), default, default, null, null, -1, -1, null);

    /// <summary>Describes a replaced item.</summary>
    /// <param name="item">The new item.</param>
    /// <param name="previous">The old item.</param>
    /// <param name="index">The index.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateUpdated(T item, T previous, int index) => new(ListChangeKind.Updated, Touch(), item, previous, null, null, index, index, null);

    /// <summary>Describes a moved item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="newIndex">The new index.</param>
    /// <param name="oldIndex">The old index.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateMoved(T item, int newIndex, int oldIndex) => new(ListChangeKind.Moved, Touch(), item, default, null, null, newIndex, oldIndex, null);

    /// <summary>Describes replacing all contents.</summary>
    /// <param name="added">The new items, which the list owns.</param>
    /// <param name="removed">The old items.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateReplaced(T[] added, T[] removed)
    {
        var sequence = Touch();

        // The list now holds exactly the array it owns, so that array is also the shared snapshot and no second copy is needed.
        Volatile.Write(ref _snapshot, added);
        return new(ListChangeKind.Replaced, sequence, default, default, added, removed, -1, -1, MirrorSnapshot());
    }

    /// <summary>Describes the net effect of an edit.</summary>
    /// <param name="before">The contents before the edit.</param>
    /// <param name="added">The added items.</param>
    /// <param name="removed">The removed items.</param>
    /// <returns>The change.</returns>
    private ListChange<T> CreateEdited(T[] before, T[] added, T[] removed)
    {
        var sequence = Touch();
        var wanted = NeedsContentsSnapshot();
        return new(ListChangeKind.Edited, sequence, default, default, added, removed, -1, -1, wanted ? SnapshotLocked() : null) { Before = wanted ? before : null };
    }

    /// <summary>Tests whether a mirror or stream observer needs the whole contents of an edit; call with the list lock held.</summary>
    /// <returns><see langword="true"/> when the contents must be captured.</returns>
    private bool NeedsContentsSnapshot() => _deferralDepth == 0
        && (Volatile.Read(ref _itemsMirror) is not null || Volatile.Read(ref _streamPipeline)?.HasObservers == true);

    /// <summary>Records a committed change and decides who delivers it; call with the list lock held.</summary>
    /// <param name="change">The change.</param>
    /// <returns><see langword="true"/> when the caller must now call <see cref="Drain"/> with <paramref name="change"/>.</returns>
    private bool Publish(in ListChange<T> change)
    {
        if (_deferralDepth != 0)
        {
            return false;
        }

        if (change.AffectsAddedAndRemoved)
        {
            _historyAddedRemoved.Record(in change);
        }

        if (change.AffectsChanged)
        {
            _historyChanged.Record(in change);
        }

        if (HasConsumers())
        {
            return BeginDrainOrQueue(in change);
        }

        if (Volatile.Read(ref _currentItems) is not null)
        {
            Volatile.Write(ref _currentStale, true);
        }

        return false;
    }

    /// <summary>Makes the caller the delivering thread, or queues the change for the thread that already is; call with the list lock held.</summary>
    /// <param name="change">The change.</param>
    /// <returns><see langword="true"/> when the caller became the delivering thread.</returns>
    private bool BeginDrainOrQueue(in ListChange<T> change)
    {
        var state = Volatile.Read(ref _drainState);
        if (state == 0)
        {
            // Only a publisher moves the state away from zero and publishers hold the list lock, so no other thread can change it here.
            Volatile.Write(ref _drainState, DrainingBit);
            return true;
        }

        return QueueBehindDelivery(in change, state);
    }

    /// <summary>Queues a change for the thread that is delivering; call with the list lock held.</summary>
    /// <param name="change">The change.</param>
    /// <param name="state">The drain state that was read last, which has the draining bit set.</param>
    /// <returns><see langword="true"/> when the delivering thread released ownership first and the caller became the delivering thread.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool QueueBehindDelivery(in ListChange<T> change, int state)
    {
        // The count goes up before the change is enqueued, so a delivering thread that fails to release ownership always finds it by taking the lock.
        while (true)
        {
            var seen = Interlocked.CompareExchange(ref _drainState, state + QueuedStep, state);
            if (seen == state)
            {
                (_pending ??= new()).Enqueue(change);
                return false;
            }

            if (seen == 0)
            {
                // The delivering thread released ownership between the read and the exchange, and nothing can claim it while this thread holds the lock.
                Volatile.Write(ref _drainState, DrainingBit);
                return true;
            }

            state = seen;
        }
    }

    /// <summary>Releases delivery ownership when nothing is queued, otherwise takes the next queued change.</summary>
    /// <param name="next">Receives the next change to deliver.</param>
    /// <returns><see langword="true"/> when the caller must deliver <paramref name="next"/>; <see langword="false"/> when ownership was released.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryTakeNext(out ListChange<T> next)
    {
        // The state is exactly the draining bit only while nothing is queued, so this releases ownership without taking the lock.
        if (Interlocked.CompareExchange(ref _drainState, 0, DrainingBit) == DrainingBit)
        {
            next = default;
            return false;
        }

        return TakeQueued(out next);
    }

    /// <summary>Takes the next queued change under the lock, or releases ownership when none is left.</summary>
    /// <param name="next">Receives the next change to deliver.</param>
    /// <returns><see langword="true"/> when the caller must deliver <paramref name="next"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TakeQueued(out ListChange<T> next)
    {
        do
        {
            lock (SynchronizationLock)
            {
                if (_pending is { Count: > 0 } pending)
                {
                    next = pending.Dequeue();
                    _ = Interlocked.Add(ref _drainState, -QueuedStep);
                    return true;
                }
            }

            // Disposal can discard the queued changes after the count was seen, so the release can succeed on a later attempt.
        }
        while (Interlocked.CompareExchange(ref _drainState, 0, DrainingBit) != DrainingBit);

        next = default;
        return false;
    }

    /// <summary>Discards the changes queued behind the delivering thread; call with the list lock held.</summary>
    private void DiscardQueued()
    {
        if (_pending is not { Count: > 0 } pending)
        {
            return;
        }

        _ = Interlocked.Add(ref _drainState, -(pending.Count * QueuedStep));
        pending.Clear();
    }

    /// <summary>Tests whether anything would observe a change; call with the list lock held.</summary>
    /// <returns><see langword="true"/> when a change must be delivered.</returns>
    private bool HasConsumers() =>
        CollectionChanged is not null
        || PropertyChanged is not null
        || HasMirrors()
        || Volatile.Read(ref _streamPipeline)?.HasObservers == true
        || Volatile.Read(ref _versionedPipeline)?.HasObservers == true
        || Volatile.Read(ref _currentItems)?.HasObservers == true;

    /// <summary>Tests whether any mirror collection was created.</summary>
    /// <returns><see langword="true"/> when a mirror exists.</returns>
    private bool HasMirrors() =>
        Volatile.Read(ref _itemsMirror) is not null
        || Volatile.Read(ref _addedMirror) is not null
        || Volatile.Read(ref _removedMirror) is not null
        || Volatile.Read(ref _changedMirror) is not null;

    /// <summary>Delivers a change and then every change queued behind it, outside the list lock.</summary>
    /// <param name="first">The change the caller owns.</param>
    /// <exception cref="Exception">Rethrows the first exception thrown by an observer after all changes were delivered.</exception>
    private void Drain(in ListChange<T> first)
    {
        Exception? failure = null;
        var change = first;
        while (true)
        {
            Dispatch(in change, ref failure);
            if (!TryTakeNext(out change))
            {
                break;
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>Delivers one change to every kind of observer, continuing past observer failures.</summary>
    /// <param name="change">The change.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private void Dispatch(in ListChange<T> change, ref Exception? failure)
    {
        if (change.Kind == ListChangeKind.Complete)
        {
            CompleteObservables(ref failure);
            return;
        }

        if (change.Kind == ListChangeKind.Refresh)
        {
            if (!IsDisposed)
            {
                EmitCurrentItems(in change, ref failure);
            }

            return;
        }

        // Once the list is disposed the remaining stages of an in-flight change are skipped, so nothing starts after Dispose returned.
        TryApplyMirrors(in change, ref failure);
        if (IsDisposed)
        {
            return;
        }

        EmitCurrentItems(in change, ref failure);
        if (IsDisposed)
        {
            return;
        }

        TryRaiseCollectionChanged(in change, ref failure);
        if (IsDisposed)
        {
            return;
        }

        TryEmitStream(in change, ref failure);
        if (!IsDisposed)
        {
            TryRaisePropertyChanged(change.Kind, ref failure);
        }
    }

    /// <summary>Applies a change to the mirror collections, recording an exception from their handlers.</summary>
    /// <param name="change">The change.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private void TryApplyMirrors(in ListChange<T> change, ref Exception? failure)
    {
        try
        {
            ApplyMirrors(in change);
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
    }

    /// <summary>Raises <see cref="CollectionChanged"/>, recording an exception from its handlers.</summary>
    /// <param name="change">The change.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private void TryRaiseCollectionChanged(in ListChange<T> change, ref Exception? failure)
    {
        try
        {
            RaiseCollectionChanged(in change);
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
    }

    /// <summary>Emits to <see cref="Stream"/>, recording an exception from its observers.</summary>
    /// <param name="change">The change.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private void TryEmitStream(in ListChange<T> change, ref Exception? failure)
    {
        try
        {
            EmitStream(in change);
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }

        if (!IsDisposed)
        {
            try
            {
                EmitVersionedStream(in change);
            }
            catch (Exception ex)
            {
                failure ??= ex;
            }
        }
    }

    /// <summary>Raises <see cref="PropertyChanged"/>, recording an exception from its handlers.</summary>
    /// <param name="kind">The kind of change.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private void TryRaisePropertyChanged(ListChangeKind kind, ref Exception? failure)
    {
        try
        {
            RaisePropertyChanged(kind);
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
    }

    /// <summary>Pushes a snapshot to the current-items observable, or marks it stale when nobody listens.</summary>
    /// <param name="change">The change.</param>
    /// <param name="failure">Receives the first observer exception.</param>
    private void EmitCurrentItems(in ListChange<T> change, ref Exception? failure)
    {
        var current = Volatile.Read(ref _currentItems);
        if (current is null || change.Kind is ListChangeKind.HistoryReset or ListChangeKind.ClearedSilent)
        {
            return;
        }

        if (!current.HasObservers)
        {
            // Mark the snapshot stale first and look for observers again afterwards. A subscriber that attaches after the first check
            // either appears in the second one and receives this change, or attaches after the mark and sees it when it checks for staleness.
            Volatile.Write(ref _currentStale, true);
            Thread.MemoryBarrier();
            if (!current.HasObservers)
            {
                return;
            }
        }

        try
        {
            current.OnNext(change.Snapshot ?? SnapshotNow());
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
    }

    /// <summary>Gets the shared snapshot of the contents now.</summary>
    /// <returns>The snapshot.</returns>
    private T[] SnapshotNow()
    {
        lock (SynchronizationLock)
        {
            return SnapshotLocked();
        }
    }

    /// <summary>Completes and releases the observable streams after the last queued change.</summary>
    /// <param name="failure">Receives the first observer exception.</param>
    private void CompleteObservables(ref Exception? failure)
    {
        var current = Volatile.Read(ref _currentItems);
        if (current is not null)
        {
            try
            {
                current.OnCompleted();
            }
            catch (Exception ex)
            {
                failure ??= ex;
            }
            finally
            {
                current.Dispose();
            }
        }

        CompleteAndDispose(Volatile.Read(ref _streamPipeline), ref failure);
        CompleteAndDispose(Volatile.Read(ref _versionedPipeline), ref failure);
    }

    /// <summary>Raises <see cref="CollectionChanged"/> for a change.</summary>
    /// <param name="change">The change.</param>
    private void RaiseCollectionChanged(in ListChange<T> change)
    {
        var handler = CollectionChanged;
        if (handler is null)
        {
            return;
        }

        var args = CreateCollectionChangedArgs(in change);
        if (args is not null)
        {
            handler(this, args);
        }
    }

    /// <summary>Raises the property-changed notifications for a change.</summary>
    /// <param name="kind">The kind of change.</param>
    private void RaisePropertyChanged(ListChangeKind kind)
    {
        if (kind is ListChangeKind.ClearedSilent or ListChangeKind.None)
        {
            return;
        }

        var handler = PropertyChanged;
        if (handler is null)
        {
            return;
        }

        if (kind is not (ListChangeKind.Updated or ListChangeKind.Moved))
        {
            handler(this, CountPropertyChangedEventArgs);
        }

        handler(this, ItemArrayPropertyChangedEventArgs);
    }
}
