// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Applies one projection to the result of another.</summary>
/// <typeparam name="T">The item type before the first projection.</typeparam>
/// <typeparam name="TMid">The item type between the projections.</typeparam>
/// <typeparam name="TResult">The item type after the second projection.</typeparam>
/// <param name="first">The first projection.</param>
/// <param name="second">The second projection.</param>
internal sealed class LiveComposedSelector<T, TMid, TResult>(Func<T, TMid> first, Func<TMid, TResult> second)
{
    /// <summary>Projects an item with both projections.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The result of the second projection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TResult Select(T item) => second(first(item));
}
