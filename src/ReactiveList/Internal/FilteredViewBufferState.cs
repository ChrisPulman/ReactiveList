// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Holds the buffered change queue, target collection, and reentrancy flags for a filtered reactive view.</summary>
/// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
/// <param name="Source">The reactive source list feeding the view.</param>
/// <param name="FilteredItems">The mutable observable collection backing the public read-only view.</param>
/// <param name="Changes">The retained structural delta buffer synchronized with <paramref name="Source"/>.</param>
internal sealed record FilteredViewBufferState<T>(
    IReactiveList<T> Source,
    ObservableCollection<T> FilteredItems,
    ViewChangeBuffer<T> Changes)
    where T : notnull
{
    /// <summary>Tracks whether an update pass is currently delivering collection notifications.</summary>
    private int _rebuilding;

    /// <summary>Tracks whether a full snapshot reconciliation is pending.</summary>
    private bool _rebuildRequested;

    /// <summary>Tracks whether the change buffer must reset from the live source before reconciling.</summary>
    private bool _refreshFromSource;

    /// <summary>Gets a value indicating whether a full snapshot reconciliation is pending.</summary>
    internal bool RebuildRequested => _rebuildRequested;

    /// <summary>Gets a value indicating whether a live-source reset is pending.</summary>
    internal bool RefreshFromSource => _refreshFromSource;

    /// <summary>Gets a value indicating whether a rebuild pass is currently active.</summary>
    internal bool IsRebuilding => Volatile.Read(ref _rebuilding) != 0;

    /// <summary>Marks a snapshot rebuild as pending.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MarkRebuildRequested() => _rebuildRequested = true;

    /// <summary>Marks both a live-source reset and snapshot rebuild as pending.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MarkRefreshFromSource()
    {
        _refreshFromSource = true;
        _rebuildRequested = true;
    }

    /// <summary>Consumes and clears the pending live-source refresh flag.</summary>
    /// <returns><see langword="true"/> when a live-source reset was pending; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ConsumeRefreshFromSource()
    {
        if (!_refreshFromSource)
        {
            return false;
        }

        _refreshFromSource = false;
        return true;
    }

    /// <summary>Consumes and clears the pending snapshot rebuild flag.</summary>
    /// <returns><see langword="true"/> when a snapshot rebuild was pending; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ConsumeRebuildRequested()
    {
        if (!_rebuildRequested)
        {
            return false;
        }

        _rebuildRequested = false;
        return true;
    }

    /// <summary>Attempts to enter the single-reconciler section.</summary>
    /// <returns><see langword="true"/> when the caller acquired rebuild ownership; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryBeginRebuild() => Interlocked.Exchange(ref _rebuilding, 1) == 0;

    /// <summary>Exits the single-reconciler section.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EndRebuild() => Volatile.Write(ref _rebuilding, 0);
}
