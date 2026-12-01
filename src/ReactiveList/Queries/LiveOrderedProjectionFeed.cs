// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// A query that projects the items of an ordered query. The order is decided on the items before the projection, so the view stays on the
/// same fused view and source subscription as the query it extends. Tests and projections added afterwards run on the projected item,
/// which runs the projection again for each test.
/// </summary>
/// <typeparam name="T">The item type before the projection.</typeparam>
/// <typeparam name="TProjected">The item type after the projection.</typeparam>
/// <param name="Inner">The recorded filters and projections before the projection.</param>
/// <param name="Order">The ordering of the items before the projection.</param>
/// <param name="Project">Projects an item.</param>
internal sealed record LiveOrderedProjectionFeed<T, TProjected>(ILiveFeed<T> Inner, IComparer<T> Order, Func<T, TProjected> Project) : ILiveFeed<TProjected>
    where T : notnull
    where TProjected : notnull
{
    /// <inheritdoc/>
    public bool IsPlain => false;

    /// <inheritdoc/>
    public object? Keyed => null;

    /// <inheritdoc/>
    public Func<TProjected, bool>? PlainPredicate => null;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveFeed<TProjected> Where(Func<TProjected, bool> predicate) =>
        this with { Inner = Inner.Where(new LiveProjectedPredicate<T, TProjected>(Project, predicate).Matches) };

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveFeed<TResult> Select<TResult>(Func<TProjected, TResult> selector)
        where TResult : notnull =>
        new LiveOrderedProjectionFeed<T, TResult>(Inner, Order, new LiveComposedSelector<T, TProjected, TResult>(Project, selector).Select);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveViewCore<TProjected> CreateView(in LiveShape<TProjected> shape, ISequencer scheduler, TimeSpan throttle) =>
        Inner.CreateProjectedView(new(Combine(shape.Order), shape.Window), Project, scheduler, throttle);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveViewCore<TOut> CreateProjectedView<TOut>(in LiveShape<TProjected> shape, Func<TProjected, TOut> project, ISequencer scheduler, TimeSpan throttle)
        where TOut : notnull =>
        Inner.CreateProjectedView(
            new(Combine(shape.Order), shape.Window),
            new LiveComposedSelector<T, TProjected, TOut>(Project, project).Select,
            scheduler,
            throttle);

    /// <inheritdoc/>
    public ILiveGroupCore<TKey, TElement> CreateGroups<TKey, TElement>(
        Func<TProjected, TKey> keySelector,
        Func<TProjected, TElement> elementSelector,
        IComparer<TProjected>? order,
        ISequencer scheduler,
        TimeSpan throttle)
        where TKey : notnull
        where TElement : notnull
    {
        LiveShape<TProjected> shape = new(order, LiveWindow.None);
        return new LiveFusedGroupCore<TKey, TProjected, TElement>(CreateView(in shape, scheduler, throttle), keySelector, elementSelector);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<int> Count(Func<TProjected, bool>? predicate) =>
        Inner.Count(predicate is null ? null : new LiveProjectedPredicate<T, TProjected>(Project, predicate).Matches);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<bool> Any(Func<TProjected, bool>? predicate) =>
        Inner.Any(predicate is null ? null : new LiveProjectedPredicate<T, TProjected>(Project, predicate).Matches);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<bool> Contains(TProjected item) =>
        Inner.Any(new LiveProjectedPredicate<T, TProjected>(Project, new LiveEquals<TProjected>(item).Matches).Matches);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<TResult> SelectMany<TResult>(Func<TProjected, IObservable<TResult>> selector) =>
        Inner.SelectMany(new LiveComposedSelector<T, TProjected, IObservable<TResult>>(Project, selector).Select);

    /// <summary>Orders the items by an ordering of their projections, and by the query's own ordering among ties.</summary>
    /// <param name="primary">The ordering of the projections, or <see langword="null"/> for the query's own ordering.</param>
    /// <returns>The ordering of the items before the projection.</returns>
    private IComparer<T> Combine(IComparer<TProjected>? primary) =>
        primary is null ? Order : new LiveProjectedOrder<T, TProjected>(primary, Project, Order);
}
