// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Plans a recorded query onto one fused view or one subscription to its source.</summary>
internal static class LivePlanner
{
    /// <summary>Gets the test a plain query applies to source items.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="T">The item type the query exposes.</typeparam>
    /// <param name="feed">The recorded query.</param>
    /// <returns>The test, or <see langword="null"/> when the query is not plain or has no filter.</returns>
    internal static Func<T, bool>? PlainPredicate<TRaw, T>(LiveFeed<TRaw, T> feed)
        where TRaw : notnull
        where T : notnull
    {
        if (!feed.Plain || !feed.HasFilter)
        {
            return null;
        }

        // A plain query exposes the source items themselves, so both delegate types are the same type.
        Func<TRaw, bool> predicate = new LiveMatcher<TRaw, T>(feed.Map, null).Matches;
        return (Func<T, bool>)(object)predicate;
    }

    /// <summary>Plans a query onto one view.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="T">The item type the query exposes.</typeparam>
    /// <param name="feed">The recorded query.</param>
    /// <param name="shape">The ordering and window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The view engine.</returns>
    internal static ILiveViewCore<T> CreateView<TRaw, T>(LiveFeed<TRaw, T> feed, in LiveShape<T> shape, ISequencer scheduler, TimeSpan throttle)
        where TRaw : notnull
        where T : notnull
    {
        var list = feed.Source as IReactiveList<TRaw>;
        if (feed.Plain && !shape.Window.IsSet)
        {
            if (shape.Order is null)
            {
                return (ILiveViewCore<T>)(object)CreatePlainFiltered(feed, list, scheduler, throttle);
            }

            if (list is not null && !feed.HasFilter)
            {
                var sorted = new SortedReactiveView<TRaw>(list, (IComparer<TRaw>)(object)shape.Order, scheduler, throttle);
                return (ILiveViewCore<T>)(object)new LiveWrappedViewCore<TRaw>(sorted.Items, sorted, sorted, sorted.Refresh, sorted);
            }
        }

        var binding = new LiveBinding<TRaw, T>(feed.Map, feed.Comparer, feed.SameRaw);
        if (list is null)
        {
            return new LiveSetEngine<TRaw, T>(feed.Source, binding, shape, throttle, scheduler);
        }

        var engine = new LiveListEngine<TRaw, T>(list, binding, shape);
        engine.Start(throttle, scheduler);
        return engine;
    }

    /// <summary>Plans a query onto one grouped view.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="T">The item type the query exposes.</typeparam>
    /// <typeparam name="TKey">The grouping key type.</typeparam>
    /// <param name="feed">The recorded query.</param>
    /// <param name="keySelector">Extracts the grouping key.</param>
    /// <param name="order">The ordering of the members, or <see langword="null"/> for source order.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The group engine.</returns>
    internal static ILiveGroupCore<TKey, T> CreateGroups<TRaw, T, TKey>(
        LiveFeed<TRaw, T> feed,
        Func<T, TKey> keySelector,
        IComparer<T>? order,
        ISequencer scheduler,
        TimeSpan throttle)
        where TRaw : notnull
        where T : notnull
        where TKey : notnull
    {
        if (feed.Plain && !feed.HasFilter && order is null && feed.Source is IReactiveList<TRaw> list)
        {
            var grouped = new GroupedReactiveView<TRaw, TKey>(list, (Func<TRaw, TKey>)(object)keySelector, scheduler, throttle);
            return (ILiveGroupCore<TKey, T>)(object)new LiveWrappedGroupCore<TKey, TRaw>(grouped);
        }

        LiveShape<T> shape = new(order, LiveWindow.None);
        var flat = CreateView(feed, in shape, scheduler, throttle);
        return new LiveFusedGroupCore<TKey, T>(flat, keySelector);
    }

    /// <summary>Plans a state stream derived from how many items a query includes.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="T">The item type the query exposes.</typeparam>
    /// <typeparam name="TOut">The reported value type.</typeparam>
    /// <param name="feed">The recorded query.</param>
    /// <param name="extra">An extra test on the exposed item, or <see langword="null"/>.</param>
    /// <param name="project">Derives the reported value from the count.</param>
    /// <returns>The state stream.</returns>
    internal static IObservable<TOut> Tally<TRaw, T, TOut>(LiveFeed<TRaw, T> feed, Func<T, bool>? extra, Func<int, TOut> project)
        where TRaw : notnull
        where T : notnull =>
        feed.Plain && !feed.HasFilter && extra is null
            ? new LiveTallyObservable<TRaw, TOut>(feed.Source, null, project, new LiveCountReader<TRaw, TOut>(feed.Source, project).Read)
            : new LiveTallyObservable<TRaw, TOut>(feed.Source, new LiveMatcher<TRaw, T>(feed.Map, extra).Matches, project, null);

    /// <summary>Plans an unordered, unwindowed query over the source items themselves onto the existing filtered view for the source.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="T">The item type the query exposes.</typeparam>
    /// <param name="feed">The recorded query.</param>
    /// <param name="list">The source as a list, or <see langword="null"/>.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The view engine.</returns>
    private static LiveWrappedViewCore<TRaw> CreatePlainFiltered<TRaw, T>(LiveFeed<TRaw, T> feed, IReactiveList<TRaw>? list, ISequencer scheduler, TimeSpan throttle)
        where TRaw : notnull
        where T : notnull
    {
        Func<TRaw, bool> filter = feed.HasFilter ? new LiveMatcher<TRaw, T>(feed.Map, null).Matches : static _ => true;
        if (list is not null)
        {
            var filtered = new FilteredReactiveView<TRaw>(list, filter, scheduler, throttle);
            return new(filtered.Items, filtered, filtered, filtered.Refresh, filtered);
        }

        var view = new ReactiveView<TRaw>(feed.Source, filter, throttle, scheduler, feed.SameRaw);
        return new(view.Items, view.Items, view, null, view);
    }
}
