// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A recorded grouping that hides the item type the groups are formed from.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The member type.</typeparam>
internal interface ILiveGroupPlan<TKey, T>
    where TKey : notnull
    where T : notnull
{
    /// <summary>Plans the grouping onto one grouped view.</summary>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns>The group engine.</returns>
    ILiveGroupCore<TKey, T> Create(ISequencer scheduler, TimeSpan throttle);
}
