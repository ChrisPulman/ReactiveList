// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Reads a value derived from a source's own count.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="TOut">The derived value type.</typeparam>
/// <param name="Source">The source.</param>
/// <param name="Project">Derives the value from the count.</param>
internal sealed record LiveCountReader<TRaw, TOut>(IReactiveSource<TRaw> Source, Func<int, TOut> Project)
    where TRaw : notnull
{
    /// <summary>Reads the value.</summary>
    /// <returns>The value derived from the source's current count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TOut Read() => Project(Source.Count);
}
