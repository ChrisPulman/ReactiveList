// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A live query that exposes a window of its ordered items, so a view can page.</summary>
/// <typeparam name="T">The item type the query exposes.</typeparam>
[System.Diagnostics.DebuggerDisplay("WindowedLiveQuery")]
public readonly record struct WindowedLiveQuery<T>
    where T : notnull
{
    /// <summary>The recorded filters and projections.</summary>
    private readonly ILiveFeed<T> _feed;

    /// <summary>The recorded ordering, or <see langword="null"/> for source order.</summary>
    private readonly IComparer<T>? _order;

    /// <summary>The recorded window.</summary>
    private readonly LiveWindow _window;

    /// <summary>Initializes a new instance of the <see cref="WindowedLiveQuery{T}"/> struct.</summary>
    /// <param name="feed">The recorded filters and projections.</param>
    /// <param name="order">The recorded ordering, or <see langword="null"/> for source order.</param>
    /// <param name="window">The recorded window.</param>
    internal WindowedLiveQuery(ILiveFeed<T> feed, IComparer<T>? order, LiveWindow window)
    {
        _feed = feed;
        _order = order;
        _window = window;
    }

    /// <summary>Exposes only the first items of the window so far, as LINQ does: <c>Take(10).Skip(2)</c> exposes the items from the third to the tenth.</summary>
    /// <param name="count">The most items to expose.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Take(int count)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(count);
        return new(_feed, _order, _window.With(new(true, count, null)));
    }

    /// <summary>Exposes only the first items of the window so far, with a count that can change over time.</summary>
    /// <param name="count">An observable of the most items to expose. The view is empty until it emits, and negative values count as zero.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Take(IObservable<int> count)
    {
        ArgumentExceptionHelper.ThrowIfNull(count);
        return new(_feed, _order, _window.With(new(true, 0, count)));
    }

    /// <summary>Leaves out the first items of the window so far, as LINQ does.</summary>
    /// <param name="count">The number of items to leave out.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Skip(int count)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(count);
        return new(_feed, _order, _window.With(new(false, count, null)));
    }

    /// <summary>Leaves out the first items of the window so far, with a count that can change over time.</summary>
    /// <param name="count">An observable of the number of items to leave out. Negative values count as zero.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Skip(IObservable<int> count)
    {
        ArgumentExceptionHelper.ThrowIfNull(count);
        return new(_feed, _order, _window.With(new(false, 0, count)));
    }

    /// <summary>Projects each item of the window into a new form. Skips and takes added afterwards apply to the same sequence.</summary>
    /// <typeparam name="TResult">The projected item type.</typeparam>
    /// <param name="selector">The projection.</param>
    /// <returns>The windowed query of projections.</returns>
    public WindowedLiveQuery<TResult> Select<TResult>(Func<T, TResult> selector)
        where TResult : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(selector);
        return _order is null
            ? new(_feed.Select(selector), null, _window)
            : new(new LiveOrderedProjectionFeed<T, TResult>(_feed, _order, selector), null, _window);
    }

    /// <summary>Creates a view with the default scheduler and throttle.</summary>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveView<T> ToView() => ToView(null, LiveQueryPlans.DefaultThrottleMs);

    /// <summary>Creates a view with the specified scheduler and the default throttle.</summary>
    /// <param name="scheduler">The scheduler that applies changes, or <see langword="null"/> for the current-thread scheduler.</param>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveView<T> ToView(ISequencer? scheduler) => ToView(scheduler, LiveQueryPlans.DefaultThrottleMs);

    /// <summary>Creates a view with the default scheduler and the specified throttle.</summary>
    /// <param name="throttleMs">The coalescing window in milliseconds.</param>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveView<T> ToView(int throttleMs) => ToView(null, throttleMs);

    /// <summary>Creates a view.</summary>
    /// <param name="scheduler">The scheduler that applies changes, or <see langword="null"/> for the current-thread scheduler.</param>
    /// <param name="throttleMs">The coalescing window in milliseconds. Zero applies changes as soon as the scheduler runs.</param>
    /// <returns>The view.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LiveView<T> ToView(ISequencer? scheduler, int throttleMs) =>
        LiveQueryPlans.View(_feed, new(_order, _window), scheduler, throttleMs);
}
