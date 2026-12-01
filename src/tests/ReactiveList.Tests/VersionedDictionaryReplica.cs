// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Keeps a copy of an integer dictionary up to date from its versioned snapshot and versioned stream.</summary>
internal sealed class VersionedDictionaryReplica : IDisposable
{
    /// <summary>The guard for the copy.</summary>
    private readonly Lock _gate = new();

    /// <summary>The dictionary being followed.</summary>
    private readonly IVersionedSnapshotSource<KeyValuePair<int, int>> _source;

    /// <summary>The copied entries.</summary>
    private readonly Dictionary<int, int> _entries = [];

    /// <summary>The subscription to the versioned stream.</summary>
    private readonly IDisposable _subscription;

    /// <summary>The version up to which the copy is current.</summary>
    private long _covered;

    /// <summary>Initializes a new instance of the <see cref="VersionedDictionaryReplica"/> class.</summary>
    /// <param name="source">The dictionary to follow.</param>
    internal VersionedDictionaryReplica(IVersionedSnapshotSource<KeyValuePair<int, int>> source)
    {
        _source = source;
        _subscription = source.VersionedStream.Subscribe(OnNext);
        lock (_gate)
        {
            Resync();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscription.Dispose();

    /// <summary>Gets a copy of the replicated entries ordered by key.</summary>
    /// <returns>The entries.</returns>
    internal KeyValuePair<int, int>[] Snapshot()
    {
        lock (_gate)
        {
            var copy = _entries.ToArray();
            Array.Sort(copy, static (left, right) => left.Key.CompareTo(right.Key));
            return copy;
        }
    }

    /// <summary>Applies one versioned notification.</summary>
    /// <param name="versioned">The notification.</param>
    private void OnNext(VersionedNotification<KeyValuePair<int, int>> versioned)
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

    /// <summary>Replaces the copy with a fresh versioned snapshot; call with the gate held.</summary>
    private void Resync()
    {
        var copy = _source.CopyVersioned(out var version);
        _entries.Clear();
        for (var i = 0; i < copy.Length; i++)
        {
            _entries[copy[i].Key] = copy[i].Value;
        }

        _covered = Math.Max(_covered, version);
    }

    /// <summary>Applies a notification to the copy; call with the gate held.</summary>
    /// <param name="notification">The notification.</param>
    private void Apply(CacheNotify<KeyValuePair<int, int>> notification)
    {
        switch (notification.Action)
        {
            case CacheAction.Added or CacheAction.Updated:
            {
                _entries[notification.Item.Key] = notification.Item.Value;
                break;
            }

            case CacheAction.Removed:
            {
                _ = _entries.Remove(notification.Item.Key);
                break;
            }

            case CacheAction.Cleared:
            {
                _entries.Clear();
                break;
            }

            case CacheAction.BatchAdded:
            {
                for (var i = 0; i < notification.Batch!.Count; i++)
                {
                    _entries[notification.Batch.Items[i].Key] = notification.Batch.Items[i].Value;
                }

                break;
            }

            case CacheAction.BatchRemoved:
            {
                for (var i = 0; i < notification.Batch!.Count; i++)
                {
                    _ = _entries.Remove(notification.Batch.Items[i].Key);
                }

                break;
            }

            case CacheAction.Reset when notification.Batch is not null:
            {
                _entries.Clear();
                for (var i = 0; i < notification.Batch.Count; i++)
                {
                    _entries[notification.Batch.Items[i].Key] = notification.Batch.Items[i].Value;
                }

                break;
            }

            case CacheAction.Reset or CacheAction.BatchOperation:
            {
                Resync();
                break;
            }

            default:
            {
                break;
            }
        }
    }
}
