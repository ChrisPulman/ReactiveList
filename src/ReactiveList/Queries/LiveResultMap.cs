// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Combines the values of one item's observable with that item.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <typeparam name="TCollection">The value type the item's observable produces.</typeparam>
/// <typeparam name="TResult">The combined value type.</typeparam>
/// <param name="Item">The item.</param>
/// <param name="Result">Combines an item with one of its values.</param>
internal sealed record LiveResultMap<T, TCollection, TResult>(T Item, Func<T, TCollection, TResult> Result)
{
    /// <summary>Combines a value with the item.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The combined value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TResult Apply(TCollection value) => Result(Item, value);
}
