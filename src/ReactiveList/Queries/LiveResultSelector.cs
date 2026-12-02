// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Combines each value an item's observable produces with the item itself.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <typeparam name="TCollection">The value type the item's observable produces.</typeparam>
/// <typeparam name="TResult">The combined value type.</typeparam>
/// <param name="Collection">Creates the observable of an item.</param>
/// <param name="Result">Combines an item with one of its values.</param>
internal sealed record LiveResultSelector<T, TCollection, TResult>(
    Func<T, IObservable<TCollection>> Collection,
    Func<T, TCollection, TResult> Result)
    where T : notnull
{
    /// <summary>Creates the combined observable of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The observable of combined values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IObservable<TResult> Observe(T item) => Collection(item).Map(new LiveResultMap<T, TCollection, TResult>(item, Result).Apply);
}
