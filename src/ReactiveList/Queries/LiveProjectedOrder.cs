// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Orders items by an ordering of their projections, and breaks ties with an earlier ordering of the items.</summary>
/// <typeparam name="T">The item type before the projection.</typeparam>
/// <typeparam name="TProjected">The item type after the projection.</typeparam>
/// <param name="primary">Orders the projections.</param>
/// <param name="project">Projects an item.</param>
/// <param name="secondary">Orders the items that tie under <paramref name="primary"/>.</param>
internal sealed class LiveProjectedOrder<T, TProjected>(IComparer<TProjected> primary, Func<T, TProjected> project, IComparer<T> secondary) : IComparer<T>
{
    /// <inheritdoc/>
    public int Compare(T? x, T? y)
    {
        var result = primary.Compare(project(x!), project(y!));
        return result != 0 ? result : secondary.Compare(x!, y!);
    }
}
