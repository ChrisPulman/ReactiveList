// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Treats two entries as the same occurrence when they hold the same source item instance.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
/// <param name="identity">Tells whether two source items are the same occurrence.</param>
internal sealed class LiveEntryOccurrenceComparer<TRaw, T>(LiveIdentityComparer<TRaw> identity) : IEqualityComparer<LiveEntry<TRaw, T>>
    where TRaw : notnull
    where T : notnull
{
    /// <inheritdoc/>
    public bool Equals(LiveEntry<TRaw, T>? x, LiveEntry<TRaw, T>? y) =>
        ReferenceEquals(x, y) || (x is not null && y is not null && identity.Equals(x.Raw, y.Raw));

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetHashCode(LiveEntry<TRaw, T> obj) => identity.GetHashCode(obj.Raw);
}
