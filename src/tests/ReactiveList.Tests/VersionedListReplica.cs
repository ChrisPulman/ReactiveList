// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Keeps a copy of a collection up to date the way a view does: subscribe to the versioned stream, take a versioned snapshot,
/// ignore notifications the snapshot already reflects, apply the rest, and take a new snapshot when a notification has no payload.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class VersionedListReplica<T> : IDisposable
    where T : notnull
{
    /// <summary>The guard for the copy.</summary>
    private readonly Lock _gate = new();

    /// <summary>The collection being followed.</summary>
    private readonly IVersionedSnapshotSource<T> _source;

    /// <summary>The copied items.</summary>
    private readonly List<T> _items = [];

    /// <summary>The subscription to the versioned stream.</summary>
    private readonly IDisposable _subscription;

    /// <summary>The version up to which the copy is current.</summary>
    private long _covered;

    /// <summary>Initializes a new instance of the <see cref="VersionedListReplica{T}"/> class.</summary>
    /// <param name="source">The collection to follow.</param>
    internal VersionedListReplica(IVersionedSnapshotSource<T> source)
    {
        _source = source;
        _subscription = source.VersionedStream.Subscribe(OnNext);
        Resync();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscription.Dispose();

    /// <summary>Gets a copy of the replicated items.</summary>
    /// <returns>The items in replica order.</returns>
    internal T[] Snapshot()
    {
        lock (_gate)
        {
            return [.. _items];
        }
    }

    /// <summary>Applies one versioned notification.</summary>
    /// <param name="versioned">The notification.</param>
    private void OnNext(VersionedNotification<T> versioned)
    {
        lock (_gate)
        {
            if (versioned.Version <= _covered)
            {
                return;
            }

            _covered = versioned.Version;
            Apply(versioned.Notification);
        }
    }

    /// <summary>Replaces the copy with a fresh versioned snapshot.</summary>
    private void Resync()
    {
        lock (_gate)
        {
            var copy = _source.CopyVersioned(out var version);
            _items.Clear();
            _items.AddRange(copy);
            _covered = version;
        }
    }

    /// <summary>Applies a notification to the copy.</summary>
    /// <param name="notification">The notification.</param>
    private void Apply(CacheNotify<T> notification)
    {
        switch (notification.Action)
        {
            case CacheAction.Added:
            {
                _items.Insert(notification.CurrentIndex < 0 ? _items.Count : notification.CurrentIndex, notification.Item!);
                break;
            }

            case CacheAction.Removed:
            {
                RemoveOne(notification);
                break;
            }

            case CacheAction.Updated:
            {
                _items[notification.CurrentIndex] = notification.Item!;
                break;
            }

            case CacheAction.Moved:
            {
                _items.RemoveAt(notification.PreviousIndex);
                _items.Insert(notification.CurrentIndex, notification.Item!);
                break;
            }

            case CacheAction.Cleared:
            {
                _items.Clear();
                break;
            }

            case CacheAction.BatchAdded:
            {
                InsertBatch(notification);
                break;
            }

            case CacheAction.BatchRemoved:
            {
                RemoveBatch(notification);
                break;
            }

            case CacheAction.Reset when notification.Batch is not null:
            {
                _items.Clear();
                InsertBatch(notification);
                break;
            }

            case CacheAction.Reset or CacheAction.BatchOperation:
            {
                var copy = _source.CopyVersioned(out var version);
                _items.Clear();
                _items.AddRange(copy);
                _covered = Math.Max(_covered, version);
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Removes one item by position when it has one, otherwise by value.</summary>
    /// <param name="notification">The notification.</param>
    private void RemoveOne(CacheNotify<T> notification)
    {
        if (notification.CurrentIndex >= 0)
        {
            _items.RemoveAt(notification.CurrentIndex);
            return;
        }

        _ = _items.Remove(notification.Item!);
    }

    /// <summary>Inserts a batch at its index, or at the end when it has none.</summary>
    /// <param name="notification">The notification.</param>
    private void InsertBatch(CacheNotify<T> notification)
    {
        var batch = notification.Batch!;
        var index = notification.CurrentIndex < 0 ? _items.Count : notification.CurrentIndex;
        for (var i = 0; i < batch.Count; i++)
        {
            _items.Insert(index + i, batch.Items[i]);
        }
    }

    /// <summary>Removes a batch by position, or by value when it has no position.</summary>
    /// <param name="notification">The notification.</param>
    private void RemoveBatch(CacheNotify<T> notification)
    {
        var batch = notification.Batch!;
        if (notification.CurrentIndex >= 0)
        {
            _items.RemoveRange(notification.CurrentIndex, batch.Count);
            return;
        }

        for (var i = 0; i < batch.Count; i++)
        {
            _ = _items.Remove(batch.Items[i]);
        }
    }
}
