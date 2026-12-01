// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Computes which items a batch edit added and removed.</summary>
internal static class ListMultisetDifference
{
    /// <summary>Compares two orderings of a list and reports the items present in one but not the other, counting duplicates.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="before">The contents before the edit.</param>
    /// <param name="after">The contents after the edit.</param>
    /// <param name="added">Receives the items only present after the edit, in list order.</param>
    /// <param name="removed">Receives the items only present before the edit, in list order.</param>
    /// <returns><see langword="true"/> when the two orderings differ at all.</returns>
    internal static bool Compute<T>(T[] before, List<T> after, out T[] added, out T[] removed)
        where T : notnull
    {
        var prefix = CommonPrefix(before, after);
        var suffix = CommonSuffix(before, after, prefix);
        var beforeLength = before.Length - prefix - suffix;
        var afterLength = after.Count - prefix - suffix;
        if (beforeLength == 0 && afterLength == 0)
        {
            added = [];
            removed = [];
            return false;
        }

        if (beforeLength == 0 || afterLength == 0)
        {
            removed = SliceArray(before, prefix, beforeLength);
            added = SliceList(after, prefix, afterLength);
            return true;
        }

        added = new DifferenceTable<T>(before, prefix, beforeLength).Unmatched(after, prefix, afterLength);
        removed = new DifferenceTable<T>(after, prefix, afterLength).Unmatched(before, prefix, beforeLength);
        return true;
    }

    /// <summary>Counts the leading items that are equal in both orderings.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="before">The contents before the edit.</param>
    /// <param name="after">The contents after the edit.</param>
    /// <returns>The length of the common prefix.</returns>
    private static int CommonPrefix<T>(T[] before, List<T> after)
    {
        var comparer = EqualityComparer<T>.Default;
        var limit = Math.Min(before.Length, after.Count);
        var prefix = 0;
        while (prefix < limit && comparer.Equals(before[prefix], after[prefix]))
        {
            prefix++;
        }

        return prefix;
    }

    /// <summary>Counts the trailing items that are equal in both orderings, outside the common prefix.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="before">The contents before the edit.</param>
    /// <param name="after">The contents after the edit.</param>
    /// <param name="prefix">The length of the common prefix.</param>
    /// <returns>The length of the common suffix.</returns>
    private static int CommonSuffix<T>(T[] before, List<T> after, int prefix)
    {
        var comparer = EqualityComparer<T>.Default;
        var limit = Math.Min(before.Length, after.Count) - prefix;
        var suffix = 0;
        while (suffix < limit && comparer.Equals(before[before.Length - 1 - suffix], after[after.Count - 1 - suffix]))
        {
            suffix++;
        }

        return suffix;
    }

    /// <summary>Copies a window of an array.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source array.</param>
    /// <param name="start">The first index.</param>
    /// <param name="length">The number of items.</param>
    /// <returns>The copy.</returns>
    private static T[] SliceArray<T>(T[] source, int start, int length)
    {
        if (length == 0)
        {
            return [];
        }

        var result = new T[length];
        Array.Copy(source, start, result, 0, length);
        return result;
    }

    /// <summary>Copies a window of a list.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="source">The source list.</param>
    /// <param name="start">The first index.</param>
    /// <param name="length">The number of items.</param>
    /// <returns>The copy.</returns>
    private static T[] SliceList<T>(List<T> source, int start, int length)
    {
        if (length == 0)
        {
            return [];
        }

        var result = new T[length];
        source.CopyTo(start, result, 0, length);
        return result;
    }

    /// <summary>Counts the items of one window so the other window can be matched against them.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    private sealed class DifferenceTable<T>
        where T : notnull
    {
        /// <summary>The number of unmatched occurrences of each non-null item.</summary>
        private readonly Dictionary<T, int> _counts;

        /// <summary>The number of unmatched null items.</summary>
        private int _nulls;

        /// <summary>Initializes a new instance of the <see cref="DifferenceTable{T}"/> class.</summary>
        /// <param name="source">The items to count.</param>
        /// <param name="start">The first index to count.</param>
        /// <param name="length">The number of items to count.</param>
        internal DifferenceTable(IList<T> source, int start, int length)
        {
            _counts = [with(length)];
            for (var i = start; i < start + length; i++)
            {
                Count(source[i]);
            }
        }

        /// <summary>Gets the items of a window that cannot be matched against the remaining counts, consuming the counts as it goes.</summary>
        /// <param name="source">The items.</param>
        /// <param name="start">The first index.</param>
        /// <param name="length">The number of items.</param>
        /// <returns>The unmatched items in order.</returns>
        internal T[] Unmatched(IList<T> source, int start, int length)
        {
            var result = new List<T>();
            for (var i = start; i < start + length; i++)
            {
                if (!TryMatch(source[i]))
                {
                    result.Add(source[i]);
                }
            }

            return [.. result];
        }

        /// <summary>Records one occurrence of an item.</summary>
        /// <param name="item">The item.</param>
        private void Count(T item)
        {
            if (item is null)
            {
                _nulls++;
                return;
            }

            _ = _counts.TryGetValue(item, out var count);
            _counts[item] = count + 1;
        }

        /// <summary>Consumes one recorded occurrence of an item.</summary>
        /// <param name="item">The item.</param>
        /// <returns><see langword="true"/> when an occurrence was recorded.</returns>
        private bool TryMatch(T item)
        {
            if (item is null)
            {
                if (_nulls == 0)
                {
                    return false;
                }

                _nulls--;
                return true;
            }

            if (!_counts.TryGetValue(item, out var count) || count == 0)
            {
                return false;
            }

            _counts[item] = count - 1;
            return true;
        }
    }
}
