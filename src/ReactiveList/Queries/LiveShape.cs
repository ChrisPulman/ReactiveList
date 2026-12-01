// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The ordering and window recorded after a query's filters and projections.</summary>
/// <typeparam name="T">The item type the query exposes.</typeparam>
/// <param name="Order">The comparer that orders the items, or <see langword="null"/> for source order.</param>
/// <param name="Window">The slice of the ordered items to expose.</param>
internal readonly record struct LiveShape<T>(IComparer<T>? Order, LiveWindow Window)
    where T : notnull;
