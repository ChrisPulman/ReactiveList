// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Holds versioned notifications back until a snapshot is applied, then replays only those newer than the snapshot.
/// A late delivery of a change older than the snapshot would otherwise overwrite the snapshot's newer state before a
/// version filter is armed.
/// </summary>
/// <typeparam name="TItem">The item type carried by the notifications.</typeparam>
/// <typeparam name="TValue">The value type of the replayed map.</typeparam>
/// <param name="replay">The replayed map.</param>
internal sealed class ReplayGate<TItem, TValue>(System.Collections.Concurrent.ConcurrentDictionary<int, TValue> replay)
{
    /// <summary>Serialises delivery against the snapshot.</summary>
    private readonly Lock _gate = new();

    /// <summary>The notifications that arrived before the snapshot, or <see langword="null"/> once it is applied.</summary>
    private List<(CacheNotify<TItem> Notification, long Version)>? _held = [];

    /// <summary>The version of the applied snapshot.</summary>
    private long _snapshotVersion;

    /// <summary>Handles one notification from the stream.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="version">The version it was published with.</param>
    /// <param name="apply">Applies a notification to the map.</param>
    internal void Receive(
        CacheNotify<TItem> notification,
        long version,
        Action<System.Collections.Concurrent.ConcurrentDictionary<int, TValue>, CacheNotify<TItem>> apply)
    {
        lock (_gate)
        {
            if (_held is not null)
            {
                _held.Add((notification, version));
            }
            else if (version > _snapshotVersion)
            {
                apply(replay, notification);
            }
        }
    }

    /// <summary>Applies the snapshot and then the held notifications newer than it.</summary>
    /// <param name="version">The snapshot version.</param>
    /// <param name="snapshot">The snapshot items.</param>
    /// <param name="seed">Writes one snapshot item into the map.</param>
    /// <param name="apply">Applies a notification to the map.</param>
    internal void Complete(
        long version,
        TItem[] snapshot,
        Action<System.Collections.Concurrent.ConcurrentDictionary<int, TValue>, TItem> seed,
        Action<System.Collections.Concurrent.ConcurrentDictionary<int, TValue>, CacheNotify<TItem>> apply)
    {
        lock (_gate)
        {
            foreach (var item in snapshot)
            {
                seed(replay, item);
            }

            foreach (var (notification, held) in _held!)
            {
                if (held > version)
                {
                    apply(replay, notification);
                }
            }

            _snapshotVersion = version;
            _held = null;
        }
    }
}
