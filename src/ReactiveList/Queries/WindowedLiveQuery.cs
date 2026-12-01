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

    /// <summary>Exposes only the first items of what remains after the skip.</summary>
    /// <param name="count">The most items to expose.</param>
    /// <returns>The windowed query.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the query already limits how many items it exposes.</exception>
    public WindowedLiveQuery<T> Take(int count)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(count);
        EnsureNoTake();
        return new(_feed, _order, _window with { Take = count });
    }

    /// <summary>Exposes only the first items of what remains after the skip, with a count that can change over time.</summary>
    /// <param name="count">An observable of the most items to expose. The view is empty until it emits, and negative values count as zero.</param>
    /// <returns>The windowed query.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the query already limits how many items it exposes.</exception>
    public WindowedLiveQuery<T> Take(IObservable<int> count)
    {
        ArgumentExceptionHelper.ThrowIfNull(count);
        EnsureNoTake();
        return new(_feed, _order, _window with { TakeSource = count });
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

    /// <summary>Rejects a second limit on the number of items.</summary>
    /// <exception cref="InvalidOperationException">Thrown when the query already limits how many items it exposes.</exception>
    private void EnsureNoTake()
    {
        if (_window.HasTake)
        {
            throw new InvalidOperationException("The query already limits how many items it exposes.");
        }
    }
}
