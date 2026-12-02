// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Checks that a change of a query output names positions that grouped members can apply exactly.</summary>
internal static class LiveGroupChanges
{
    /// <summary>Tells whether a change names positions and items that the groups can apply exactly.</summary>
    /// <param name="e">The change.</param>
    /// <param name="count">The number of items of the output the groups hold.</param>
    /// <returns><see langword="false"/> when the change is not an add, remove, replace or move of held positions.</returns>
    internal static bool Fits(NotifyCollectionChangedEventArgs e, int count) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewItems is not null && e.NewStartingIndex >= 0 && e.NewStartingIndex <= count,
            NotifyCollectionChangedAction.Remove => e.OldItems is { } removed && e.OldStartingIndex >= 0 && e.OldStartingIndex + removed.Count <= count,
            NotifyCollectionChangedAction.Replace => e.NewItems is { Count: 1 } && (uint)e.NewStartingIndex < (uint)count,
            NotifyCollectionChangedAction.Move => (uint)e.OldStartingIndex < (uint)count && (uint)e.NewStartingIndex < (uint)count,
            _ => false
        };
}
