// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Replays list notifications into a counting multiset so tests can compare it with the list.</summary>
internal sealed class ListReplica
{
    /// <summary>The guard for the counts.</summary>
    private readonly Lock _gate = new();

    /// <summary>The replayed item counts.</summary>
    private readonly Dictionary<int, int> _counts = [];

    /// <summary>Gets a value indicating whether any count ever dropped below zero.</summary>
    internal bool WentNegative { get; private set; }

    /// <summary>Applies a notification to the counts.</summary>
    /// <param name="notification">The notification to replay.</param>
    internal void Apply(CacheNotify<int> notification)
    {
        lock (_gate)
        {
            switch (notification.Action)
            {
                case CacheAction.Added:
                {
                    Change(notification.Item, 1);
                    break;
                }

                case CacheAction.Removed:
                {
                    Change(notification.Item, -1);
                    break;
                }

                case CacheAction.Cleared:
                {
                    _counts.Clear();
                    break;
                }

                case CacheAction.BatchAdded:
                {
                    for (var i = 0; i < notification.Batch!.Count; i++)
                    {
                        Change(notification.Batch.Items[i], 1);
                    }

                    break;
                }

                case CacheAction.BatchRemoved:
                {
                    for (var i = 0; i < notification.Batch!.Count; i++)
                    {
                        Change(notification.Batch.Items[i], -1);
                    }

                    break;
                }

                default:
                    break;
            }
        }
    }

    /// <summary>Checks whether the replayed counts equal the given contents.</summary>
    /// <param name="contents">The contents to compare with.</param>
    /// <returns><see langword="true"/> when the multisets are equal.</returns>
    internal bool Matches(int[] contents)
    {
        lock (_gate)
        {
            var expected = new Dictionary<int, int>();
            foreach (var item in contents)
            {
                expected[item] = expected.TryGetValue(item, out var n) ? n + 1 : 1;
            }

            return expected.Count == _counts.Count && Enumerable.All(expected, p => _counts.TryGetValue(p.Key, out var n) && n == p.Value);
        }
    }

    /// <summary>Adjusts one count, dropping it when it reaches zero.</summary>
    /// <param name="item">The item to adjust.</param>
    /// <param name="delta">The change to apply.</param>
    private void Change(int item, int delta)
    {
        var next = (_counts.TryGetValue(item, out var current) ? current : 0) + delta;
        if (next < 0)
        {
            WentNegative = true;
            return;
        }

        if (next == 0)
        {
            _ = _counts.Remove(item);
        }
        else
        {
            _counts[item] = next;
        }
    }
}
