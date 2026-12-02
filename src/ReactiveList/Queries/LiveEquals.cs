// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Tests items for equality with one item.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Item">The item to compare with.</param>
internal sealed record LiveEquals<T>(T Item)
{
    /// <summary>Tests an item.</summary>
    /// <param name="candidate">The candidate.</param>
    /// <returns><see langword="true"/> when the candidate equals <see cref="Item"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Matches(T candidate) => EqualityComparer<T>.Default.Equals(candidate, Item);
}
