// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A source together with the filters and projections a query recorded, hiding the source item type.</summary>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal interface ILiveFeed<T>
    where T : notnull
{
    /// <summary>Gets a value indicating whether the query exposes the source items themselves, filtered at most.</summary>
    bool IsPlain { get; }

    /// <summary>Gets the keyed source behind the query when it exposes the source items themselves, or <see langword="null"/>.</summary>
    object? Keyed { get; }

    /// <summary>Gets the test a plain query applies to source items, or <see langword="null"/> when it applies none.</summary>
    Func<T, bool>? PlainPredicate { get; }

    /// <summary>Records a filter.</summary>
    /// <param name="predicate">The filter.</param>
    /// <returns>The extended feed.</returns>
    ILiveFeed<T> Where(Func<T, bool> predicate);

    /// <summary>Records a projection.</summary>
    /// <typeparam name="TResult">The projected item type.</typeparam>
    /// <param name="selector">The projection.</param>
    /// <returns>The extended feed.</returns>
    ILiveFeed<TResult> Select<TResult>(Func<T, TResult> selector)
        where TResult : notnull;

    /// <summary>Plans the query onto one view.</summary>
    /// <param name="shape">The ordering and window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The view engine.</returns>
    ILiveViewCore<T> CreateView(in LiveShape<T> shape, ISequencer scheduler, TimeSpan throttle);

    /// <summary>Plans the query onto one view, orders and windows its items and then projects the survivors.</summary>
    /// <typeparam name="TOut">The projected item type.</typeparam>
    /// <param name="shape">The ordering and window, applied to the items before the projection.</param>
    /// <param name="project">Projects an item that remains in the window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The view engine.</returns>
    ILiveViewCore<TOut> CreateProjectedView<TOut>(in LiveShape<T> shape, Func<T, TOut> project, ISequencer scheduler, TimeSpan throttle)
        where TOut : notnull;

    /// <summary>Plans the query onto one grouped view.</summary>
    /// <typeparam name="TKey">The grouping key type.</typeparam>
    /// <typeparam name="TElement">The member type.</typeparam>
    /// <param name="keySelector">Extracts the grouping key.</param>
    /// <param name="elementSelector">Extracts the member from an item.</param>
    /// <param name="order">The ordering of the members, or <see langword="null"/> for source order.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The group engine.</returns>
    ILiveGroupCore<TKey, TElement> CreateGroups<TKey, TElement>(
        Func<T, TKey> keySelector,
        Func<T, TElement> elementSelector,
        IComparer<T>? order,
        ISequencer scheduler,
        TimeSpan throttle)
        where TKey : notnull
        where TElement : notnull;

    /// <summary>Plans the number of included items as a state stream.</summary>
    /// <param name="predicate">An extra test, or <see langword="null"/>.</param>
    /// <returns>The state stream.</returns>
    IObservable<int> Count(Func<T, bool>? predicate);

    /// <summary>Plans whether any item is included as a state stream.</summary>
    /// <param name="predicate">An extra test, or <see langword="null"/>.</param>
    /// <returns>The state stream.</returns>
    IObservable<bool> Any(Func<T, bool>? predicate);

    /// <summary>Plans whether an item is included as a state stream.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The state stream.</returns>
    IObservable<bool> Contains(T item);

    /// <summary>Plans the merge of one observable per included item.</summary>
    /// <typeparam name="TResult">The merged value type.</typeparam>
    /// <param name="selector">Creates the observable of an item.</param>
    /// <returns>The merged observable.</returns>
    IObservable<TResult> SelectMany<TResult>(Func<T, IObservable<TResult>> selector);
}
