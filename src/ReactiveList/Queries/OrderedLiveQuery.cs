// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// A live query whose items are ordered. Over an ordered source such as a list, items that compare equal keep source order. Over a sharded
/// source, which has no order, they keep the order in which the view received them, so add a final key that is unique when ties matter.
/// </summary>
/// <typeparam name="T">The item type the query exposes.</typeparam>
[System.Diagnostics.DebuggerDisplay("OrderedLiveQuery")]
public readonly record struct OrderedLiveQuery<T>
    where T : notnull
{
    /// <summary>The recorded filters and projections.</summary>
    private readonly ILiveFeed<T> _feed;

    /// <summary>The recorded ordering.</summary>
    private readonly IComparer<T> _order;

    /// <summary>Initializes a new instance of the <see cref="OrderedLiveQuery{T}"/> struct.</summary>
    /// <param name="feed">The recorded filters and projections.</param>
    /// <param name="order">The recorded ordering.</param>
    internal OrderedLiveQuery(ILiveFeed<T> feed, IComparer<T> order)
    {
        _feed = feed;
        _order = order;
    }

    /// <summary>Keeps the items that satisfy a condition. The items that remain keep their order.</summary>
    /// <param name="predicate">The condition.</param>
    /// <returns>The extended query.</returns>
    public OrderedLiveQuery<T> Where(Func<T, bool> predicate)
    {
        ArgumentExceptionHelper.ThrowIfNull(predicate);
        return new(_feed.Where(predicate), _order);
    }

    /// <summary>Projects each ordered item into a new form. The projections keep the order of the items they come from.</summary>
    /// <typeparam name="TResult">The projected item type.</typeparam>
    /// <param name="selector">The projection.</param>
    /// <returns>The extended query. A condition added to it tests the projection, and runs the projection again for each test.</returns>
    public LiveQuery<TResult> Select<TResult>(Func<T, TResult> selector)
        where TResult : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(selector);
        return new(new LiveOrderedProjectionFeed<T, TResult>(_feed, _order, selector));
    }

    /// <summary>Breaks ties ascending by another key.</summary>
    /// <typeparam name="TKey">The sort key type.</typeparam>
    /// <param name="keySelector">Takes the sort key from an item.</param>
    /// <returns>The extended query.</returns>
    public OrderedLiveQuery<T> ThenBy<TKey>(Func<T, TKey> keySelector) =>
        new(_feed, new LiveThenComparer<T>(_order, LiveQueryPlans.Key(keySelector, null, descending: false)));

    /// <summary>Breaks ties ascending by another key.</summary>
    /// <typeparam name="TKey">The sort key type.</typeparam>
    /// <param name="keySelector">Takes the sort key from an item.</param>
    /// <param name="comparer">Compares two keys.</param>
    /// <returns>The extended query.</returns>
    public OrderedLiveQuery<T> ThenBy<TKey>(Func<T, TKey> keySelector, IComparer<TKey> comparer) =>
        new(_feed, new LiveThenComparer<T>(_order, LiveQueryPlans.Key(keySelector, comparer, descending: false)));

    /// <summary>Breaks ties descending by another key.</summary>
    /// <typeparam name="TKey">The sort key type.</typeparam>
    /// <param name="keySelector">Takes the sort key from an item.</param>
    /// <returns>The extended query.</returns>
    public OrderedLiveQuery<T> ThenByDescending<TKey>(Func<T, TKey> keySelector) =>
        new(_feed, new LiveThenComparer<T>(_order, LiveQueryPlans.Key(keySelector, null, descending: true)));

    /// <summary>Breaks ties descending by another key.</summary>
    /// <typeparam name="TKey">The sort key type.</typeparam>
    /// <param name="keySelector">Takes the sort key from an item.</param>
    /// <param name="comparer">Compares two keys.</param>
    /// <returns>The extended query.</returns>
    public OrderedLiveQuery<T> ThenByDescending<TKey>(Func<T, TKey> keySelector, IComparer<TKey> comparer) =>
        new(_feed, new LiveThenComparer<T>(_order, LiveQueryPlans.Key(keySelector, comparer, descending: true)));

    /// <summary>Groups the ordered items by a key. Members of each group keep the query's order.</summary>
    /// <typeparam name="TKey">The grouping key type.</typeparam>
    /// <param name="keySelector">Takes the grouping key from an item.</param>
    /// <returns>The grouped query.</returns>
    public GroupedLiveQuery<TKey, T> GroupBy<TKey>(Func<T, TKey> keySelector)
        where TKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(keySelector);
        return new(new LiveGroupPlan<TKey, T, T>(_feed, keySelector, LiveMaps.Same, _order));
    }

    /// <summary>Groups the ordered items by a key and holds a value taken from each item in the groups. Members of each group keep the query's order.</summary>
    /// <typeparam name="TKey">The grouping key type.</typeparam>
    /// <typeparam name="TElement">The type of the values the groups hold.</typeparam>
    /// <param name="keySelector">Takes the grouping key from an item.</param>
    /// <param name="elementSelector">Takes the value a group holds from an item.</param>
    /// <returns>The grouped query.</returns>
    public GroupedLiveQuery<TKey, TElement> GroupBy<TKey, TElement>(Func<T, TKey> keySelector, Func<T, TElement> elementSelector)
        where TKey : notnull
        where TElement : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(keySelector);
        ArgumentExceptionHelper.ThrowIfNull(elementSelector);
        return new(new LiveGroupPlan<TKey, T, TElement>(_feed, keySelector, elementSelector, _order));
    }

    /// <summary>Exposes only the first items.</summary>
    /// <param name="count">The most items to expose.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Take(int count)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(count);
        return new(_feed, _order, LiveWindow.None.With(new(true, count, null)));
    }

    /// <summary>Exposes only the first items, with a count that can change over time.</summary>
    /// <param name="count">An observable of the most items to expose. The view is empty until it emits, and negative values count as zero.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Take(IObservable<int> count)
    {
        ArgumentExceptionHelper.ThrowIfNull(count);
        return new(_feed, _order, LiveWindow.None.With(new(true, 0, count)));
    }

    /// <summary>Leaves out the first items.</summary>
    /// <param name="count">The number of items to leave out.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Skip(int count)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(count);
        return new(_feed, _order, LiveWindow.None.With(new(false, count, null)));
    }

    /// <summary>Leaves out the first items, with a count that can change over time.</summary>
    /// <param name="count">An observable of the number of items to leave out. Negative values count as zero.</param>
    /// <returns>The windowed query.</returns>
    public WindowedLiveQuery<T> Skip(IObservable<int> count)
    {
        ArgumentExceptionHelper.ThrowIfNull(count);
        return new(_feed, _order, LiveWindow.None.With(new(false, 0, count)));
    }

    /// <summary>Merges the observable each item produces into one sequence. The order does not affect the result.</summary>
    /// <typeparam name="TResult">The merged value type.</typeparam>
    /// <param name="selector">
    /// Creates the observable of an item. It is subscribed when the item enters the query and unsubscribed once when the item leaves,
    /// is replaced by a different instance (an equal copy counts as a replacement for reference types), or the subscription is disposed.
    /// Setting an item to the instance it already holds keeps its subscription.
    /// </param>
    /// <returns>The merged sequence.</returns>
    public IObservable<TResult> SelectMany<TResult>(Func<T, IObservable<TResult>> selector)
    {
        ArgumentExceptionHelper.ThrowIfNull(selector);
        return _feed.SelectMany(selector);
    }

    /// <summary>Merges the observable each item produces into one sequence, combining every value with its item. The order does not affect the result.</summary>
    /// <typeparam name="TCollection">The value type of an item's observable.</typeparam>
    /// <typeparam name="TResult">The combined value type.</typeparam>
    /// <param name="collectionSelector">Creates the observable of an item.</param>
    /// <param name="resultSelector">Combines an item with one of its values.</param>
    /// <returns>The merged sequence.</returns>
    public IObservable<TResult> SelectMany<TCollection, TResult>(
        Func<T, IObservable<TCollection>> collectionSelector,
        Func<T, TCollection, TResult> resultSelector)
    {
        ArgumentExceptionHelper.ThrowIfNull(collectionSelector);
        ArgumentExceptionHelper.ThrowIfNull(resultSelector);
        return _feed.SelectMany(new LiveResultSelector<T, TCollection, TResult>(collectionSelector, resultSelector).Observe);
    }

    /// <summary>Reports how many items the query includes, now and whenever the number changes.</summary>
    /// <returns>The state stream, which completes when the source is disposed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<int> Count() => _feed.Count(null);

    /// <summary>Reports whether the query includes any item, now and whenever that changes.</summary>
    /// <returns>The state stream, which completes when the source is disposed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<bool> Any() => _feed.Any(null);

    /// <summary>Reports whether the query includes an item, now and whenever that changes.</summary>
    /// <param name="item">The item to look for.</param>
    /// <returns>The state stream, which completes when the source is disposed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<bool> Contains(T item) => _feed.Contains(item);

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
        LiveQueryPlans.View(_feed, new(_order, LiveWindow.None), scheduler, throttleMs);
}
