// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Describes which items a stream projection holds and how to rebuild it from the source.</summary>
/// <typeparam name="T">The projected element type.</typeparam>
/// <param name="Matches">Returns whether an item belongs in the projection.</param>
/// <param name="Snapshot">Reads the matching items from the source, or <see langword="null"/> when the projection cannot rebuild itself.</param>
/// <param name="ExpectedCount">Returns the exact number of items the projection must hold when the source is quiet, or <see langword="null"/> when unknown.</param>
/// <param name="SameEntry">Tells whether two items are the same source entry, or <see langword="null"/> when updates always name the replaced item.</param>
/// <param name="PreviousIsReliable">Whether the source names the replaced item in update notifications. Keyed sources do not, so their notifications carry a default value there.</param>
internal sealed record ProjectionRules<T>(
    Func<T, bool> Matches,
    Func<SourceSnapshot<T>>? Snapshot,
    Func<int>? ExpectedCount,
    Func<T, T, bool>? SameEntry = null,
    bool PreviousIsReliable = true);
