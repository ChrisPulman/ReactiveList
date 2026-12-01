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
