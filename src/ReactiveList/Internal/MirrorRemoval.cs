// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Finds and removes the earliest occurrence of each item of a batch from an ordered mirror with one pass over it.</summary>
internal static class MirrorRemoval
{
    /// <summary>Finds the earliest occurrence of every batch item by identity for reference types and by value for value types.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The mirror.</param>
    /// <param name="batch">The items to find.</param>
    /// <param name="trackRepeats">Whether to report that a found item also occurs elsewhere in the mirror.</param>
    /// <param name="removedAt">Receives the ascending mirror indices of the found occurrences.</param>
    /// <param name="repeated">Receives whether a found item occurs more than once in the mirror.</param>
    /// <returns>The number of occurrences found, which is smaller than the batch when an item is missing.</returns>
    internal static int Find<T>(List<T> items, PooledBatch<T> batch, bool trackRepeats, int[] removedAt, out bool repeated)
        where T : notnull
    {
        var counts = Count(batch);
        var seen = trackRepeats ? new Dictionary<ItemKey<T>, int>(counts.Count, ItemComparison.SameItemComparer<T>()) : null;
        var found = 0;
        for (var i = 0; i < items.Count && (trackRepeats || found < batch.Count); i++)
        {
            ItemKey<T> key = new(items[i]);
            if (!counts.ContainsKey(key))
            {
                continue;
            }

            if (seen is not null)
            {
                DictionaryCompat.Increment(seen, key);
            }

            if (found >= batch.Count || !DictionaryCompat.TryConsume(counts, key))
            {
                continue;
            }

            removedAt[found] = i;
            found++;
        }

        repeated = seen is not null && HasRepeat(seen);
        return found;
    }

    /// <summary>Removes the items at the given ascending indices with one pass.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The mirror.</param>
    /// <param name="removedAt">The ascending indices to remove.</param>
    /// <param name="count">The number of indices.</param>
    /// <returns>The removed items in index order.</returns>
    internal static T[] Compact<T>(List<T> items, int[] removedAt, int count)
    {
        var removed = new T[count];
        var write = 0;
        var next = 0;
        for (var read = 0; read < items.Count; read++)
        {
            if (next < count && removedAt[next] == read)
            {
                removed[next] = items[read];
                next++;
                continue;
            }

            items[write] = items[read];
            write++;
        }

        items.RemoveRange(write, items.Count - write);
        return removed;
    }

    /// <summary>Counts how many times each item occurs in a batch.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="batch">The batch.</param>
    /// <returns>The occurrence count of each item.</returns>
    private static Dictionary<ItemKey<T>, int> Count<T>(PooledBatch<T> batch)
    {
        var counts = new Dictionary<ItemKey<T>, int>(batch.Count, ItemComparison.SameItemComparer<T>());
        for (var i = 0; i < batch.Count; i++)
        {
            DictionaryCompat.Increment(counts, new(batch.Items[i]));
        }

        return counts;
    }

    /// <summary>Checks whether any counted item occurs more than once.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="occurrences">The occurrence counts.</param>
    /// <returns><see langword="true"/> when an item occurs more than once.</returns>
    private static bool HasRepeat<T>(Dictionary<ItemKey<T>, int> occurrences)
    {
        foreach (var pair in occurrences)
        {
            if (pair.Value > 1)
            {
                return true;
            }
        }

        return false;
    }
}
