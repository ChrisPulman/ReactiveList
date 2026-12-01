// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Turns the state a public query recorded into views, shared by every query shape.</summary>
internal static class LiveQueryPlans
{
    /// <summary>The default view throttle interval in milliseconds.</summary>
    internal const int DefaultThrottleMs = 50;

    /// <summary>Creates a flat view.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="feed">The recorded filters and projections.</param>
    /// <param name="shape">The ordering and window.</param>
    /// <param name="scheduler">The scheduler that applies changes, or <see langword="null"/> for the current-thread scheduler.</param>
    /// <param name="throttleMs">The coalescing window in milliseconds.</param>
    /// <returns>The view.</returns>
    internal static LiveView<T> View<T>(ILiveFeed<T> feed, in LiveShape<T> shape, ISequencer? scheduler, int throttleMs)
        where T : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(feed);
        return new(feed.CreateView(in shape, scheduler ?? ReactiveListScheduler.CurrentThread, TimeSpan.FromMilliseconds(throttleMs)));
    }

    /// <summary>Creates a grouped view.</summary>
    /// <typeparam name="TKey">The grouping key type.</typeparam>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="feed">The recorded filters and projections.</param>
    /// <param name="keySelector">Extracts the grouping key.</param>
    /// <param name="order">The ordering of the members, or <see langword="null"/> for source order.</param>
    /// <param name="scheduler">The scheduler that applies changes, or <see langword="null"/> for the current-thread scheduler.</param>
    /// <param name="throttleMs">The coalescing window in milliseconds.</param>
    /// <returns>The view.</returns>
    internal static LiveGroupView<TKey, T> Groups<TKey, T>(
        ILiveFeed<T> feed,
        Func<T, TKey> keySelector,
        IComparer<T>? order,
        ISequencer? scheduler,
        int throttleMs)
        where TKey : notnull
        where T : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(feed);
        return new(feed.CreateGroups(keySelector, order, scheduler ?? ReactiveListScheduler.CurrentThread, TimeSpan.FromMilliseconds(throttleMs)));
    }

    /// <summary>Records a sort key.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <typeparam name="TKey">The sort key type.</typeparam>
    /// <param name="keySelector">Takes the sort key from an item.</param>
    /// <param name="keyComparer">Compares two keys, or <see langword="null"/> for the default comparer.</param>
    /// <param name="descending">Whether larger keys come first.</param>
    /// <returns>The comparer.</returns>
    internal static IComparer<T> Key<T, TKey>(Func<T, TKey> keySelector, IComparer<TKey>? keyComparer, bool descending)
        where T : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(keySelector);
        return new LiveKeyComparer<T, TKey>(keySelector, keyComparer, descending);
    }
}
