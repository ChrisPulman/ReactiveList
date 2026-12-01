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
    /// <summary>Synchronizes notification producers with the consuming view.</summary>
    private readonly Lock _gate = new();

    /// <summary>The notifications retained until the view drains them.</summary>
    private readonly Queue<PendingNotification<T>> _pending = [];

    /// <summary>The source mirrored by <see cref="Items"/>.</summary>
    private readonly IReactiveSource<T> _source;

    /// <summary>The source revision already covered by an explicit snapshot.</summary>
    private long _coveredVersion;

    /// <summary>The source revision of the most recently applied notification or snapshot.</summary>
    private long _appliedVersion;

    /// <summary>Whether a batch notification was applied and the mirror has not been compared with the source since.</summary>
    private bool _verifyPending;

    /// <summary>Whether the buffer has been disposed.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ViewChangeBuffer{T}"/> class.</summary>
    /// <param name="source">The source to mirror.</param>
    internal ViewChangeBuffer(IReactiveSource<T> source)
    {
        ThrowHelper.ThrowIfNull(source);
        _source = source;
        Reset();
    }

    /// <summary>Gets the source items after the consumed notifications.</summary>
    internal List<T> Items { get; } = [];

    /// <summary>Gets whether notifications remain to be consumed.</summary>
    internal bool HasPending
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count > 0;
            }
        }
    }

    /// <summary>Finds an occurrence, preferring reference identity over value equality.</summary>
    /// <param name="items">The collection to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    internal static int FindIndex(IEnumerable<T> items, T item)
    {
        var index = 0;
        var equalIndex = -1;
        foreach (var candidate in items)
        {
            if (!typeof(T).IsValueType && ReferenceEquals(candidate, item))
            {
                return index;
            }

            if (equalIndex < 0 && EqualityComparer<T>.Default.Equals(candidate, item))
            {
                equalIndex = index;
            }

            index++;
        }

        return equalIndex;
    }

    /// <summary>Compares two items by reference for reference types and by value for value types.</summary>
    /// <param name="left">The first item.</param>
    /// <param name="right">The second item.</param>
    /// <returns><see langword="true"/> when the items are the same occurrence.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SameItem(T? left, T? right) =>
        typeof(T).IsValueType
            ? EqualityComparer<T>.Default.Equals(left!, right!)
            : ReferenceEquals(left, right);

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
                _pending.Enqueue(new(notification, version));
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
        var version = _source.Version;
        T[] snapshot = [.. _source];
        while (version != _source.Version)
        {
            version = _source.Version;
            snapshot = [.. _source];
        }

        lock (_gate)
        {
            _coveredVersion = version;
        }

        _appliedVersion = version;
        _verifyPending = false;
        Items.Clear();
        Items.AddRange(snapshot);
    }

    /// <summary>Compares the mirror with the source once every notification has been applied and repairs any difference.</summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="sink">The sink that is told when the mirror is replaced.</param>
    internal void VerifyAtHead<TSink>(TSink sink)
        where TSink : IViewMirrorSink<T>
    {
        if (!_verifyPending)
        {
            return;
        }

        var version = _source.Version;
        if (version != _appliedVersion)
        {
            return;
        }

        T[] snapshot = [.. _source];
        if (version != _source.Version)
        {
            return;
        }

        _verifyPending = false;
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
            while (_pending.Count > 0)
            {
                _pending.Dequeue().Notification.Batch?.Dispose();
            }
        }
    }

    /// <summary>Takes the next notification not already represented by an explicit snapshot.</summary>
    /// <param name="pending">The retained notification.</param>
    /// <returns>Whether a notification was available.</returns>
    private bool TryTake(out PendingNotification<T> pending)
    {
        lock (_gate)
        {
            while (_pending.Count > 0)
            {
                var candidate = _pending.Dequeue();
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
            CacheAction.Refreshed => ApplyRefreshed(notification, sink),
            CacheAction.Cleared => ApplyCleared(sink),
            CacheAction.BatchAdded => ApplyBatchAdded(notification, sink),
            _ => false
        };

        if (!applied)
        {
            ResetFromSource(sink);
        }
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
        _verifyPending = true;
        sink.ItemsInserted(index, batch.Count);
        return true;
    }

    /// <summary>Finds the mirror index of an item, trusting the notification index when it still holds the item.</summary>
    /// <param name="hint">The index carried by the notification.</param>
    /// <param name="item">The item to locate.</param>
    /// <returns>The index, or -1 when the item is not in the mirror.</returns>
    private int LocateIndex(int hint, T item) =>
        hint >= 0 && hint < Items.Count && SameItem(Items[hint], item)
            ? hint
            : FindIndex(Items, item);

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
            if (!SameItem(snapshot[i], Items[i]))
            {
                return false;
            }
        }

        return true;
    }
}
