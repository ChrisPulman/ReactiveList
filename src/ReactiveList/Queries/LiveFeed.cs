// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The state a query recorded: a source and the filters and projections applied to its items.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
/// <param name="Source">The source.</param>
/// <param name="Map">The recorded filters and projections.</param>
/// <param name="Plain">Whether the query exposes the source items themselves.</param>
/// <param name="HasFilter">Whether a filter was recorded.</param>
/// <param name="Comparer">Tells whether two source items are equal.</param>
/// <param name="SameRaw">Tells whether two source items are the same entry of a keyed source, or <see langword="null"/>.</param>
/// <param name="KeyedSource">The keyed source for a plain query over a dictionary, or <see langword="null"/>.</param>
internal sealed record LiveFeed<TRaw, T>(
    IReactiveSource<TRaw> Source,
    LiveTryMap<TRaw, T> Map,
    bool Plain,
    bool HasFilter,
    IEqualityComparer<TRaw> Comparer,
    Func<TRaw, TRaw, bool>? SameRaw,
    object? KeyedSource) : ILiveFeed<T>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Gets the keyed source behind the query when it exposes the source items themselves, or <see langword="null"/>.</summary>
    public object? Keyed => Plain ? KeyedSource : null;

    /// <summary>Gets the test a plain query applies to source items, or <see langword="null"/> when it applies none.</summary>
    public Func<T, bool>? PlainPredicate => LivePlanner.PlainPredicate(this);

    /// <inheritdoc/>
    public ILiveFeed<T> Where(Func<T, bool> predicate) =>
        this with { Map = LiveMaps.Filter(Map, predicate), HasFilter = true };

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveFeed<TResult> Select<TResult>(Func<T, TResult> selector)
        where TResult : notnull =>
        new LiveFeed<TRaw, TResult>(Source, LiveMaps.Select(Map, selector), false, HasFilter, Comparer, SameRaw, null);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveViewCore<T> CreateView(in LiveShape<T> shape, ISequencer scheduler, TimeSpan throttle) =>
        LivePlanner.CreateView(this, in shape, scheduler, throttle);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveViewCore<TOut> CreateProjectedView<TOut>(in LiveShape<T> shape, Func<T, TOut> project, ISequencer scheduler, TimeSpan throttle)
        where TOut : notnull =>
        new LiveProjectedViewCore<T, TOut>(LivePlanner.CreateView(this, in shape, scheduler, throttle), project);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveGroupCore<TKey, TElement> CreateGroups<TKey, TElement>(
        Func<T, TKey> keySelector,
        Func<T, TElement> elementSelector,
        IComparer<T>? order,
        ISequencer scheduler,
        TimeSpan throttle)
        where TKey : notnull
        where TElement : notnull =>
        LivePlanner.CreateGroups(this, keySelector, elementSelector, order, scheduler, throttle);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<int> Count(Func<T, bool>? predicate) => LivePlanner.Tally(this, predicate, static count => count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<bool> Any(Func<T, bool>? predicate) => LivePlanner.Tally(this, predicate, static count => count > 0);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<bool> Contains(T item) =>
        LivePlanner.Tally(this, new LiveEquals<T>(item).Matches, static count => count > 0);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<TResult> SelectMany<TResult>(Func<T, IObservable<TResult>> selector) =>
        new LiveMergeObservable<TRaw, T, TResult>(Source, new(Map, Comparer, SameRaw), selector);
}
