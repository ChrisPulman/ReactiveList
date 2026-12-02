// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Creates, evaluates and compares the entries of one query.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveBinding<TRaw, T>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Initializes a new instance of the <see cref="LiveBinding{TRaw, T}"/> class.</summary>
    /// <param name="map">The recorded filters and projections.</param>
    /// <param name="comparer">Tells whether two source items are equal.</param>
    /// <param name="sameRaw">Tells whether two source items are the same entry of a keyed source, or <see langword="null"/>.</param>
    internal LiveBinding(LiveTryMap<TRaw, T> map, IEqualityComparer<TRaw> comparer, Func<TRaw, TRaw, bool>? sameRaw)
    {
        Map = map;
        Comparer = comparer;
        SameRaw = sameRaw;
        Identity = new(comparer);

        // A value type has no instance identity, so the search by value already finds the occurrence.
        Occurrence = typeof(TRaw).IsValueType ? null : new(Identity);
    }

    /// <summary>Gets the recorded filters and projections.</summary>
    internal LiveTryMap<TRaw, T> Map { get; }

    /// <summary>Gets the comparer that tells whether two source items are equal.</summary>
    internal IEqualityComparer<TRaw> Comparer { get; }

    /// <summary>Gets the comparer that tells whether two source items are the same occurrence: the same instance for reference types.</summary>
    internal LiveIdentityComparer<TRaw> Identity { get; }

    /// <summary>Gets the comparer that finds the entry holding one source item instance, or <see langword="null"/> for value types.</summary>
    internal LiveEntryOccurrenceComparer<TRaw, T>? Occurrence { get; }

    /// <summary>Gets the test for two source items being the same entry of a keyed source, or <see langword="null"/>.</summary>
    internal Func<TRaw, TRaw, bool>? SameRaw { get; }

    /// <summary>Evaluates an entry and tells whether it belongs in the query.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when the entry belongs in the query.</returns>
    internal static bool Matches(LiveEntry<TRaw, T> entry)
    {
        entry.Resolve();
        return entry.Included;
    }

    /// <summary>Creates an entry that is evaluated when first needed.</summary>
    /// <param name="raw">The source item.</param>
    /// <returns>The entry.</returns>
    internal LiveEntry<TRaw, T> CreateEntry(TRaw raw) => new(raw, this);

    /// <summary>Tells whether two entries are the same entry of a keyed source.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns><see langword="true"/> when both name the same key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool SameEntry(LiveEntry<TRaw, T> left, LiveEntry<TRaw, T> right) => SameRaw!(left.Raw, right.Raw);
}
