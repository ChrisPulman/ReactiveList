// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Locates item occurrences in a view, treating reference types by identity and value types by value.</summary>
internal static class ItemComparison
{
    /// <summary>Finds an occurrence, preferring reference identity over value equality.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The collection to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    internal static int FindIndex<T>(IEnumerable<T> items, T item)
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

    /// <summary>Finds the first occurrence in a list, preferring reference identity over value equality, without allocating an enumerator.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The list to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    internal static int FindIndex<T>(IList<T> items, T item)
    {
        if (typeof(T).IsValueType)
        {
            return items.IndexOf(item);
        }

        var equalIndex = -1;
        for (var i = 0; i < items.Count; i++)
        {
            var candidate = items[i];
            if (ReferenceEquals(candidate, item))
            {
                return i;
            }

            if (equalIndex < 0 && EqualityComparer<T>.Default.Equals(candidate, item))
            {
                equalIndex = i;
            }
        }

        return equalIndex;
    }

    /// <summary>Finds the last occurrence in a list, preferring reference identity over value equality, without allocating an enumerator.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The list to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    internal static int FindLastIndex<T>(IList<T> items, T item)
    {
        if (typeof(T).IsValueType && item is not IEquatable<T>)
        {
            // The default comparer boxes its argument on every call for a struct such as KeyValuePair, so box the target once.
            object boxed = item!;
            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (items[i]!.Equals(boxed))
                {
                    return i;
                }
            }

            return -1;
        }

        var equalIndex = -1;
        for (var i = items.Count - 1; i >= 0; i--)
        {
            var candidate = items[i];
            if (!typeof(T).IsValueType && ReferenceEquals(candidate, item))
            {
                return i;
            }

            if (equalIndex < 0 && EqualityComparer<T>.Default.Equals(candidate, item))
            {
                equalIndex = i;
            }
        }

        return equalIndex;
    }

    /// <summary>Gets the comparer that treats two items as the same occurrence the way <see cref="SameItem{T}"/> does.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <returns>The comparer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IdentityItemComparer<T> SameItemComparer<T>() => IdentityItemComparer<T>.Instance;

    /// <summary>Compares two items by reference for reference types and by value for value types.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="left">The first item.</param>
    /// <param name="right">The second item.</param>
    /// <returns><see langword="true"/> when the items are the same occurrence.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SameItem<T>(T? left, T? right) =>
        typeof(T).IsValueType
            ? EqualityComparer<T>.Default.Equals(left!, right!)
            : ReferenceEquals(left, right);
}
