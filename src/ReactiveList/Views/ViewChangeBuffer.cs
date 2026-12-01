// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif

/// <summary>Retains source notifications until a view drains them and keeps an ordered mirror of the source.</summary>
/// <typeparam name="T">The source item type.</typeparam>
internal sealed class ViewChangeBuffer<T>
    where T : notnull
{
    /// <summary>The batch size above which a positionless removal finds its items with one pass over the mirror.</summary>
    private const int OnePassMinimum = 8;

    /// <summary>Synchronizes notification producers with the consuming view.</summary>
    private readonly Lock _gate = new();

    /// <summary>The source mirrored by <see cref="Items"/>.</summary>
    private readonly IReactiveSource<T> _source;

    /// <summary>Whether the source publishes each change with its version, so the mirror never needs a confirming copy.</summary>
    private readonly bool _versioned;

    /// <summary>Whether the source declares that items cannot change in place.</summary>
    private readonly bool _ignoreRefreshes;

    /// <summary>The notifications retained until the view drains them, created when the first one has to wait.</summary>
    private Queue<PendingNotification<T>>? _pending;

    /// <summary>The number of retained notifications, readable without the lock.</summary>
    private int _pendingCount;

    /// <summary>The notification handed straight to the consuming drain, or <see langword="null"/>. Only the consuming thread touches it.</summary>
    private CacheNotify<T>? _inline;

    /// <summary>The source revision of <see cref="_inline"/>.</summary>
    private long _inlineVersion;

    /// <summary>The source revision already covered by an explicit snapshot.</summary>
    private long _coveredVersion;

    /// <summary>The source revision of the most recently applied notification or snapshot.</summary>
    private long _appliedVersion;

    /// <summary>Whether a batch notification was applied and the mirror has not been compared with the source since.</summary>
    private bool _verifyPending;

    /// <summary>Whether more than one batch is unverified, which needs a full comparison instead of a range check.</summary>
    private bool _verifyFull;

    /// <summary>The first mirror index of the range inserted by the unverified batch.</summary>
    private int _verifyStart;

    /// <summary>The length of the range inserted by the unverified batch, or zero for a removal.</summary>
    private int _verifyLength;

    /// <summary>Whether the buffer has been disposed.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ViewChangeBuffer{T}"/> class.</summary>
    /// <param name="source">The source to mirror.</param>
    /// <param name="takeSnapshot">Whether to copy the source now, or leave that to the caller once it is subscribed.</param>
    internal ViewChangeBuffer(IReactiveSource<T> source, bool takeSnapshot = true)
    {
        ArgumentExceptionHelper.ThrowIfNull(source);
        _source = source;
        _versioned = source is IVersionedSnapshotSource<T>;
        _ignoreRefreshes = source is IReactiveSourceWithOptions { Options.ItemsAreImmutable: true };
        if (takeSnapshot)
        {
            Reset();
        }
    }

    /// <summary>Gets the source items after the consumed notifications.</summary>
    internal List<T> Items { get; } = [];

    /// <summary>Gets whether notifications remain to be consumed.</summary>
    internal bool HasPending => Volatile.Read(ref _pendingCount) != 0;

    /// <summary>Hands a notification straight to the consuming drain, skipping the queue and its lock.</summary>
    /// <param name="notification">The source notification.</param>
    /// <param name="version">The source revision that produced the notification.</param>
    /// <remarks>Only the thread that owns the drain may call this, and only while nothing is retained, so the delivery order holds.</remarks>
    internal void SetInline(CacheNotify<T> notification, long version)
    {
        _inline = notification;
        _inlineVersion = version;
    }

    /// <summary>Returns the pooled batch of a notification that was handed to the drain but never applied.</summary>
    internal void ReleaseInline()
    {
        _inline?.Batch?.Dispose();
        _inline = null;
    }

    /// <summary>Retains a notification until the view drains it.</summary>
    /// <param name="notification">The source notification.</param>
    /// <param name="version">The source revision that produced the notification.</param>
    /// <returns><see langword="true"/> when the notification was retained.</returns>
    internal bool Capture(CacheNotify<T> notification, long version)
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                var pending = _pending ??= new();
                pending.Enqueue(new(notification, version));
                Volatile.Write(ref _pendingCount, pending.Count);
                return true;
            }
        }

        notification.Batch?.Dispose();
        return false;
    }

    /// <summary>Applies the next retained notification that is not already covered by a snapshot.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="sink">The sink that receives the structural changes.</param>
    /// <returns><see langword="true"/> when a notification was consumed.</returns>
    internal bool ApplyNext<TSink>(TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (!TryTake(out var pending))
        {
            return false;
        }

        try
        {
            Apply(pending, sink);
        }
        finally
        {
            pending.Notification.Batch?.Dispose();
        }

        return true;
    }

    /// <summary>Replaces the mirror with a consistent snapshot of the source and excludes already covered queued notifications.</summary>
    internal void Reset()
    {
        var (snapshot, version) = ViewSourceRules.ReadVersioned(_source);

        lock (_gate)
        {
            _coveredVersion = version;
        }

        _appliedVersion = version;
        _verifyPending = false;
        _verifyFull = false;
        Items.Clear();
        Items.AddRange(snapshot);
    }

    /// <summary>Compares the mirror with the source once every notification has been applied and repairs any difference.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="sink">The sink that is told when the mirror is replaced.</param>
    internal void VerifyAtHead<TSink>(TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        // Versioned notifications are applied exactly once on top of a consistent copy, so there is nothing to confirm.
        if (!_verifyPending || _versioned)
        {
            return;
        }

        var version = _source.Version;
        if (version != _appliedVersion)
        {
            return;
        }

        if (!_verifyFull && _source is IReadOnlyList<T> list && ConfirmsBatch(list))
        {
            if (version == _source.Version)
            {
                _verifyPending = false;
            }

            return;
        }

        var snapshot = ViewSourceRules.ReadSource(_source);
        if (version != _source.Version)
        {
            return;
        }

        _verifyPending = false;
        _verifyFull = false;
        if (MatchesMirror(snapshot))
        {
            return;
        }

        ResetFromSource(sink);
    }

    /// <summary>Drops every retained notification and stops accepting new ones.</summary>
    internal void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            while (_pending is { Count: > 0 } pending)
            {
                pending.Dequeue().Notification.Batch?.Dispose();
            }

            Volatile.Write(ref _pendingCount, 0);
        }
    }

    /// <summary>Takes the next notification not already represented by an explicit snapshot, starting with the one handed straight to the drain.</summary>
    /// <param name="pending">The retained notification.</param>
    /// <returns>Whether a notification was available.</returns>
    private bool TryTake(out PendingNotification<T> pending)
    {
        if (_inline is { } inline)
        {
            _inline = null;
            if (_inlineVersion > Volatile.Read(ref _coveredVersion))
            {
                pending = new(inline, _inlineVersion);
                return true;
            }

            inline.Batch?.Dispose();
        }

        if (Volatile.Read(ref _pendingCount) == 0)
        {
            pending = default;
            return false;
        }

        lock (_gate)
        {
            while (_pending is { Count: > 0 } pendingQueue)
            {
                var candidate = pendingQueue.Dequeue();
                Volatile.Write(ref _pendingCount, pendingQueue.Count);
                if (candidate.Version <= _coveredVersion)
                {
                    candidate.Notification.Batch?.Dispose();
                    continue;
                }

                pending = candidate;
                return true;
            }
        }

        pending = default;
        return false;
    }

    /// <summary>Applies one notification to the mirror and reports the change to the sink.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="pending">The notification to apply.</param>
    /// <param name="sink">The sink that receives the structural changes.</param>
    private void Apply<TSink>(PendingNotification<T> pending, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        var notification = pending.Notification;
        _appliedVersion = pending.Version;
        var applied = notification.Action switch
        {
            CacheAction.Added => ApplyAdded(notification, sink),
            CacheAction.Removed => ApplyRemoved(notification, sink),
            CacheAction.Updated => ApplyUpdated(notification, sink),
            CacheAction.Moved => ApplyMoved(notification, sink),
            CacheAction.Refreshed => _ignoreRefreshes || ApplyRefreshed(notification, sink),
            CacheAction.Cleared => ApplyCleared(sink),
            CacheAction.Reset => ApplyReset(notification.Batch, sink),
            CacheAction.BatchAdded => ApplyBatchAdded(notification, sink),
            CacheAction.BatchRemoved => ApplyBatchRemoved(notification, sink),
            _ => false
        };

        if (!applied)
        {
            ResetFromSource(sink);
        }
    }

    /// <summary>Replaces the mirror with the exact contents of a reset batch.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="batch">The source snapshot.</param>
    /// <param name="sink">The sink that receives structural changes.</param>
    /// <returns>Whether the reset carried a snapshot.</returns>
    private bool ApplyReset<TSink>(PooledBatch<T>? batch, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (batch is null)
        {
            return false;
        }

        Items.Clear();
        for (var i = 0; i < batch.Count; i++)
        {
            Items.Add(batch.Items[i]);
        }

        sink.MirrorReset();
        return true;
    }

    /// <summary>Applies a single add.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the mirror stayed consistent.</returns>
    private bool ApplyAdded<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (notification.Item is not { } item)
        {
            return false;
        }

        var index = notification.CurrentIndex;
        if (index < 0 || index > Items.Count)
        {
            index = Items.Count;
        }

        Items.Insert(index, item);
        sink.ItemsInserted(index, 1);
        return true;
    }

    /// <summary>Applies a single removal.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the mirror stayed consistent.</returns>
    private bool ApplyRemoved<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (notification.Item is not { } item)
        {
            return false;
        }

        var index = LocateIndex(notification.CurrentIndex, item);
        if (index < 0)
        {
            return false;
        }

        Items.RemoveAt(index);
        sink.ItemRemoved(index, item);
        return true;
    }

    /// <summary>Applies a single replacement.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the mirror stayed consistent.</returns>
    private bool ApplyUpdated<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (notification.Item is not { } current || notification.Previous is not { } previous)
        {
            return false;
        }

        var index = LocateIndex(notification.CurrentIndex, previous);
        if (index < 0)
        {
            return false;
        }

        Items[index] = current;
        sink.ItemReplaced(index, previous, current);
        return true;
    }

    /// <summary>Applies a single move.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the mirror stayed consistent.</returns>
    private bool ApplyMoved<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        var oldIndex = notification.PreviousIndex;
        var newIndex = notification.CurrentIndex;
        if (oldIndex < 0 || oldIndex >= Items.Count || newIndex < 0 || newIndex >= Items.Count)
        {
            return false;
        }

        var item = Items[oldIndex];
        Items.RemoveAt(oldIndex);
        Items.Insert(newIndex, item);
        sink.ItemMoved(oldIndex, newIndex, item);
        return true;
    }

    /// <summary>Applies a single in-place refresh.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the mirror stayed consistent.</returns>
    private bool ApplyRefreshed<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (notification.Item is not { } item)
        {
            return false;
        }

        var index = LocateIndex(notification.CurrentIndex, item);
        if (index < 0)
        {
            return false;
        }

        sink.ItemRefreshed(index, item);
        return true;
    }

    /// <summary>Applies a clear.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="sink">The sink.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private bool ApplyCleared<TSink>(TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        Items.Clear();
        sink.MirrorCleared();
        return true;
    }

    /// <summary>Applies a range add.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the batch carried its items.</returns>
    private bool ApplyBatchAdded<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (notification.Batch is not { } batch)
        {
            return false;
        }

        var index = notification.CurrentIndex;
        if (index < 0 || index > Items.Count)
        {
            index = Items.Count;
        }

        Items.InsertRange(index, new ArraySegment<T>(batch.Items, 0, batch.Count));
        MarkUnverified(index, batch.Count);
        sink.BatchStarted(batch.Count);
        try
        {
            sink.ItemsInserted(index, batch.Count);
        }
        finally
        {
            sink.BatchEnded();
        }

        return true;
    }

    /// <summary>Applies a range removal by removing each carried item from the mirror.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="notification">The notification.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>Whether the batch carried its items and the mirror held every one.</returns>
    private bool ApplyBatchRemoved<TSink>(CacheNotify<T> notification, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (notification.Batch is not { } batch)
        {
            return false;
        }

        var start = notification.CurrentIndex;
        if (start >= 0 && !MatchesRemovalRange(start, batch))
        {
            return false;
        }

        return (start < 0 && batch.Count > OnePassMinimum && TryRemoveInOnePass(batch, sink))
            || RemoveOneByOne(batch, start, sink);
    }

    /// <summary>Removes each carried item from the mirror with its own search, or at the named position.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="batch">The removed items.</param>
    /// <param name="start">The mirror index of every removal, or a negative value to search for each item.</param>
    /// <param name="sink">The sink that receives the structural changes.</param>
    /// <returns>Whether the mirror held every item.</returns>
    private bool RemoveOneByOne<TSink>(PooledBatch<T> batch, int start, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        var ambiguous = false;
        sink.BatchStarted(batch.Count);
        try
        {
            for (var i = 0; i < batch.Count; i++)
            {
                var item = batch.Items[i];
                var index = start >= 0 ? start : ItemComparison.FindIndex(Items, item);
                if (index < 0)
                {
                    return false;
                }

                // Legacy notifications without positions may have removed a later equal item.
                ambiguous |= !_versioned && start < 0 && HasAnotherOccurrence(index, item);
                Items.RemoveAt(index);
                sink.ItemRemoved(index, item);
            }
        }
        finally
        {
            sink.BatchEnded();
        }

        MarkUnverified(0, 0);
        _verifyFull |= ambiguous;
        return true;
    }

    /// <summary>
    /// Removes the earliest occurrence of every carried item with a single pass over the mirror instead of one search per item.
    /// Nothing changes when an item is not found by identity, so the caller can fall back to the searching path.
    /// </summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="batch">The removed items.</param>
    /// <param name="sink">The sink that receives the structural changes.</param>
    /// <returns><see langword="true"/> when every item was found and removed.</returns>
    private bool TryRemoveInOnePass<TSink>(PooledBatch<T> batch, TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        var removedAt = new int[batch.Count];

        // Legacy sources may have removed a later equal item, which only a full comparison with the source can tell.
        var found = MirrorRemoval.Find(Items, batch, !_versioned, removedAt, out var repeated);
        if (found < batch.Count)
        {
            return false;
        }

        var removed = MirrorRemoval.Compact(Items, removedAt, found);
        sink.BatchStarted(batch.Count);
        try
        {
            for (var k = 0; k < found; k++)
            {
                sink.ItemRemoved(removedAt[k] - k, removed[k]);
            }
        }
        finally
        {
            sink.BatchEnded();
        }

        MarkUnverified(0, 0);
        _verifyFull |= repeated;
        return true;
    }

    /// <summary>Checks that a positional removal matches the mirror before publishing any changes.</summary>
    /// <param name="start">The first item to remove.</param>
    /// <param name="batch">The expected removed items.</param>
    /// <returns>Whether all items match at their original positions.</returns>
    private bool MatchesRemovalRange(int start, PooledBatch<T> batch)
    {
        if (start > Items.Count - batch.Count)
        {
            return false;
        }

        for (var i = 0; i < batch.Count; i++)
        {
            if (!ItemComparison.SameItem(Items[start + i], batch.Items[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether an item occurs again after an index.</summary>
    /// <param name="index">The index of the occurrence already found.</param>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> when another occurrence follows.</returns>
    private bool HasAnotherOccurrence(int index, T item)
    {
        if (typeof(T).IsValueType)
        {
            return Items.IndexOf(item, index + 1) >= 0;
        }

        for (var i = index + 1; i < Items.Count; i++)
        {
            if (ItemComparison.SameItem(Items[i], item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Records that a batch was applied from a notification whose result has not been compared with the source.</summary>
    /// <param name="start">The first mirror index the batch inserted.</param>
    /// <param name="length">The number of items inserted, or zero for a removal.</param>
    private void MarkUnverified(int start, int length)
    {
        if (_versioned)
        {
            return;
        }

        _verifyFull = _verifyPending;
        _verifyPending = true;
        _verifyStart = start;
        _verifyLength = length;
    }

    /// <summary>Checks the mirror size and the most recently inserted range against the source without copying it.</summary>
    /// <param name="list">The source viewed as a list.</param>
    /// <returns><see langword="true"/> when the size and the inserted range agree.</returns>
    private bool ConfirmsBatch(IReadOnlyList<T> list)
    {
        try
        {
            if (list.Count != Items.Count)
            {
                return false;
            }

            for (var i = _verifyStart; i < _verifyStart + _verifyLength; i++)
            {
                if (!ItemComparison.SameItem(list[i], Items[i]))
                {
                    return false;
                }
            }

            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            // The source shrank while it was being read, so the full comparison decides.
            return false;
        }
    }

    /// <summary>Finds the mirror index of an item, trusting the notification index when it still holds the item.</summary>
    /// <param name="hint">The index carried by the notification.</param>
    /// <param name="item">The item to locate.</param>
    /// <returns>The index, or -1 when the item is not in the mirror.</returns>
    private int LocateIndex(int hint, T item) =>
        hint >= 0 && hint < Items.Count && ItemComparison.SameItem(Items[hint], item)
            ? hint
            : ItemComparison.FindIndex(Items, item);

    /// <summary>Replaces the mirror from the source and tells the sink to rebuild.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="sink">The sink.</param>
    private void ResetFromSource<TSink>(TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        Reset();
        sink.MirrorReset();
    }

    /// <summary>Checks whether the mirror holds exactly the supplied items in order.</summary>
    /// <param name="snapshot">The source snapshot.</param>
    /// <returns><see langword="true"/> when the mirror matches.</returns>
    private bool MatchesMirror(T[] snapshot)
    {
        if (snapshot.Length != Items.Count)
        {
            return false;
        }

        for (var i = 0; i < snapshot.Length; i++)
        {
            if (!ItemComparison.SameItem(snapshot[i], Items[i]))
            {
                return false;
            }
        }

        return true;
    }
}
