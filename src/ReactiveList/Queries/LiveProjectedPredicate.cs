// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Applies a test to the projection of an item.</summary>
/// <typeparam name="T">The item type before the projection.</typeparam>
/// <typeparam name="TProjected">The item type after the projection.</typeparam>
/// <param name="project">Projects an item.</param>
/// <param name="predicate">The test.</param>
internal sealed class LiveProjectedPredicate<T, TProjected>(Func<T, TProjected> project, Func<TProjected, bool> predicate)
{
    /// <summary>Tests the projection of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The outcome of the test on the projection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Matches(T item) => predicate(project(item));
}
