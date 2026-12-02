// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides <see cref="List{T}"/> operations that need a different implementation on .NET Framework.</summary>
internal static class ListCompat
{
#if NETFRAMEWORK
    /// <summary>The capacity given to an empty list that must grow.</summary>
    private const int MinimumGrowth = 4;

    /// <summary>The factor by which a full list grows.</summary>
    private const int GrowthFactor = 2;
#endif

    /// <summary>Makes sure a list can hold at least a number of items, growing geometrically so repeated calls stay cheap.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="list">The list.</param>
    /// <param name="capacity">The number of items the list must be able to hold.</param>
    internal static void EnsureCapacity<T>(List<T> list, int capacity)
    {
#if NETFRAMEWORK
        var current = list.Capacity;
        if (current >= capacity)
        {
            return;
        }

        var doubled = current == 0 ? MinimumGrowth : current * GrowthFactor;
        list.Capacity = Math.Max(capacity, doubled);
#else
        _ = list.EnsureCapacity(capacity);
#endif
    }

    /// <summary>Appends a span of items to a list without allocating.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="list">The list.</param>
    /// <param name="items">The items to append.</param>
    internal static void AddRange<T>(List<T> list, ReadOnlySpan<T> items)
    {
#if NETFRAMEWORK
        EnsureCapacity(list, list.Count + items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            list.Add(items[i]);
        }
#else
        list.AddRange(items);
#endif
    }

    /// <summary>Gets a span over the items, copying only if the backing storage is not accessible.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items to read.</param>
    /// <returns>A span over the items. Do not modify the source while using the span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<T> AsSpanOrCopy<T>(IEnumerable<T> items) => items switch
    {
        T[] array => array,
#if !NETFRAMEWORK
        List<T> list => CollectionsMarshal.AsSpan(list),
#endif
        _ => CopyToArray(items)
    };

    /// <summary>Copies a sequence to a new array.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items to copy.</param>
    /// <returns>The copied items.</returns>
    private static T[] CopyToArray<T>(IEnumerable<T> items)
    {
        if (items is not ICollection<T> collection)
        {
            return [.. items];
        }

        var copy = new T[collection.Count];
        collection.CopyTo(copy, 0);
        return copy;
    }
}
