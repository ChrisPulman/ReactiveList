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

    /// <summary>Gets the items of a list as a span without copying where the runtime allows it.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="list">The list.</param>
    /// <returns>A span over the items; the list must not be modified while the span is in use.</returns>
    /// <remarks>On .NET Framework the span covers a copy, because the backing array of a list cannot be reached.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<T> AsSpan<T>(List<T> list) =>
#if NETFRAMEWORK
        list.ToArray();
#else
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
#endif
}
