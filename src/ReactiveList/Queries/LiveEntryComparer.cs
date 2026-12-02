// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Orders entries by the item the query exposes.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveEntryComparer<TRaw, T> : IComparer<LiveEntry<TRaw, T>>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Orders the exposed items.</summary>
    private readonly IComparer<T> _order;

    /// <summary>Initializes a new instance of the <see cref="LiveEntryComparer{TRaw, T}"/> class.</summary>
    /// <param name="order">Orders the exposed items.</param>
    internal LiveEntryComparer(IComparer<T> order) => _order = order;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(LiveEntry<TRaw, T>? x, LiveEntry<TRaw, T>? y) => _order.Compare(x!.Value, y!.Value);
}
