// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A recorded filter applied after the stage it follows.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The exposed item type.</typeparam>
/// <param name="Inner">The stage this filter follows.</param>
/// <param name="Predicate">The predicate applied to the exposed item.</param>
internal sealed record LiveFilterStage<TRaw, T>(LiveTryMap<TRaw, T> Inner, Func<T, bool> Predicate)
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Applies the stage this filter follows and then the predicate.</summary>
    /// <param name="raw">The source item.</param>
    /// <param name="value">Receives the exposed item when the source item passes.</param>
    /// <returns><see langword="true"/> when the source item belongs in the query.</returns>
    internal bool TryMap(TRaw raw, out T value) => Inner(raw, out value) && Predicate(value);
}
