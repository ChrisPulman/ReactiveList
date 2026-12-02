// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Applies the filters and projections a query recorded to one source item.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
/// <param name="raw">The source item.</param>
/// <param name="value">Receives the exposed item when the source item passes.</param>
/// <returns><see langword="true"/> when the source item belongs in the query.</returns>
internal delegate bool LiveTryMap<TRaw, T>(TRaw raw, out T value)
    where TRaw : notnull
    where T : notnull;
