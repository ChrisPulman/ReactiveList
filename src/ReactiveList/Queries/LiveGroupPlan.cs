// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A grouping of the items a query exposes by a key, with a member taken from each item.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="TIn">The item type the query exposes.</typeparam>
/// <typeparam name="T">The member type.</typeparam>
/// <param name="Feed">The recorded filters and projections.</param>
/// <param name="KeySelector">Takes the grouping key from an item.</param>
/// <param name="ElementSelector">Takes the member from an item.</param>
/// <param name="Order">The ordering of the members, or <see langword="null"/> for source order.</param>
internal sealed record LiveGroupPlan<TKey, TIn, T>(
    ILiveFeed<TIn> Feed,
    Func<TIn, TKey> KeySelector,
    Func<TIn, T> ElementSelector,
    IComparer<TIn>? Order) : ILiveGroupPlan<TKey, T>
    where TKey : notnull
    where TIn : notnull
    where T : notnull
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ILiveGroupCore<TKey, T> Create(ISequencer scheduler, TimeSpan throttle) =>
        Feed.CreateGroups(KeySelector, ElementSelector, Order, scheduler, throttle);
}
