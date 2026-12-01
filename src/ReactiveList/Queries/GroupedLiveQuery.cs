// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A live query whose items are grouped by a key.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
[System.Diagnostics.DebuggerDisplay("GroupedLiveQuery")]
public readonly record struct GroupedLiveQuery<TKey, T>
    where TKey : notnull
    where T : notnull
{
    /// <summary>The recorded filters and projections.</summary>
    private readonly ILiveFeed<T> _feed;

    /// <summary>Takes the grouping key from an item.</summary>
    private readonly Func<T, TKey> _keySelector;

    /// <summary>The ordering of the members, or <see langword="null"/> for source order.</summary>
    private readonly IComparer<T>? _order;

    /// <summary>Initializes a new instance of the <see cref="GroupedLiveQuery{TKey, T}"/> struct.</summary>
    /// <param name="feed">The recorded filters and projections.</param>
    /// <param name="keySelector">Takes the grouping key from an item.</param>
    /// <param name="order">The ordering of the members, or <see langword="null"/> for source order.</param>
    internal GroupedLiveQuery(ILiveFeed<T> feed, Func<T, TKey> keySelector, IComparer<T>? order)
    {
        _feed = feed;
        _keySelector = keySelector;
        _order = order;
    }

    /// <summary>Creates a view with the default scheduler and throttle.</summary>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveGroupView<TKey, T> ToView() => ToView(null, LiveQueryPlans.DefaultThrottleMs);

    /// <summary>Creates a view with the specified scheduler and the default throttle.</summary>
    /// <param name="scheduler">The scheduler that applies changes, or <see langword="null"/> for the current-thread scheduler.</param>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveGroupView<TKey, T> ToView(ISequencer? scheduler) => ToView(scheduler, LiveQueryPlans.DefaultThrottleMs);

    /// <summary>Creates a view with the default scheduler and the specified throttle.</summary>
    /// <param name="throttleMs">The coalescing window in milliseconds.</param>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveGroupView<TKey, T> ToView(int throttleMs) => ToView(null, throttleMs);

    /// <summary>Creates a view.</summary>
    /// <param name="scheduler">The scheduler that applies changes, or <see langword="null"/> for the current-thread scheduler.</param>
    /// <param name="throttleMs">The coalescing window in milliseconds. Zero applies changes as soon as the scheduler runs.</param>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveGroupView<TKey, T> ToView(ISequencer? scheduler, int throttleMs) =>
        LiveQueryPlans.Groups(_feed, _keySelector, _order, scheduler, throttleMs);
}
