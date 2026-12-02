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
            if (typeof(T).IsValueType ? EqualityComparer<T>.Default.Equals(candidate, item) : ReferenceEquals(candidate, item))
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
        if (!typeof(T).IsValueType)
        {
            return FindLastReferenceIndex(items, item);
        }

        return item is IEquatable<T> ? FindLastValueIndex(items, item) : FindLastBoxedIndex(items, item);
    }

    /// <summary>Finds the last occurrence of an item with a caller-supplied comparer, for structs whose default equality allocates.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The list to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <param name="comparer">The comparer that decides equality.</param>
    /// <returns>The matching index, or -1.</returns>
    internal static int FindLastIndex<T>(IList<T> items, T item, IEqualityComparer<T> comparer)
    {
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (comparer.Equals(items[i], item))
            {
                return i;
            }
        }

        return -1;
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

    /// <summary>Finds the last occurrence of a struct that does not implement <see cref="IEquatable{T}"/>, boxing the target once.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The list to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    private static int FindLastBoxedIndex<T>(IList<T> items, T item)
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

    /// <summary>Finds the last occurrence of an equatable struct, stopping at the first match from the end.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The list to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    private static int FindLastValueIndex<T>(IList<T> items, T item)
    {
        // The list search is vectorized for primitive items, which matters when the item is absent and the whole list is scanned.
        if (items is List<T> list)
        {
            return list.LastIndexOf(item);
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Finds the last occurrence of a reference, preferring identity over equality.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The list to search.</param>
    /// <param name="item">The occurrence to locate.</param>
    /// <returns>The matching index, or -1.</returns>
    private static int FindLastReferenceIndex<T>(IList<T> items, T item)
    {
        var equalIndex = -1;
        for (var i = items.Count - 1; i >= 0; i--)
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
}
