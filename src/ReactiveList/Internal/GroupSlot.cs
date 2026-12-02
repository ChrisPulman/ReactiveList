// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>One group of a grouped view with its mutable members and public wrapper.</summary>
/// <typeparam name="TKey">The grouping key type.</typeparam>
/// <typeparam name="T">The member type.</typeparam>
/// <param name="Key">The group key.</param>
/// <param name="Items">The mutable members.</param>
/// <param name="Group">The public group wrapper.</param>
internal sealed record GroupSlot<TKey, T>(TKey Key, BatchObservableCollection<T> Items, ReactiveGroup<TKey, T> Group)
    where TKey : notnull;
