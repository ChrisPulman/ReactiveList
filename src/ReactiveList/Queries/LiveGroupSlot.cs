// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>One group of a fused grouped view.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The member type.</typeparam>
/// <param name="Members">The mutable members.</param>
/// <param name="Group">The public group wrapper.</param>
/// <param name="Reader">The members as a list that can be read from any thread.</param>
internal sealed record LiveGroupSlot<TKey, T>(BatchObservableCollection<T> Members, ReactiveGroup<TKey, T> Group, LiveGroupMembers<T> Reader)
    where TKey : notnull;
