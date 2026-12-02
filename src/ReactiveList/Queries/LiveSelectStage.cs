// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A recorded projection applied after the stage it follows.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="TMid">The item type the previous stage exposes.</typeparam>
/// <typeparam name="T">The exposed item type.</typeparam>
/// <param name="Inner">The stage this projection follows.</param>
/// <param name="Selector">The projection.</param>
internal sealed record LiveSelectStage<TRaw, TMid, T>(LiveTryMap<TRaw, TMid> Inner, Func<TMid, T> Selector)
    where TRaw : notnull
    where TMid : notnull
    where T : notnull
{
    /// <summary>Applies the stage this projection follows and then the projection.</summary>
    /// <param name="raw">The source item.</param>
    /// <param name="value">Receives the exposed item when the source item passes.</param>
    /// <returns><see langword="true"/> when the source item belongs in the query.</returns>
    internal bool TryMap(TRaw raw, out T value)
    {
        if (Inner(raw, out var middle))
        {
            value = Selector(middle);
            return true;
        }

        value = default!;
        return false;
    }
}
