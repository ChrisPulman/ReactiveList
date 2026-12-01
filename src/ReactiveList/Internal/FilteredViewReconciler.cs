// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Reconciles buffered source deltas and snapshots into filtered reactive view collections.</summary>
internal static class FilteredViewReconciler
{
    /// <summary>Subscribes a filtered view buffer to source change sets with optional throttling.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="state">The filtered view buffer state.</param>
    /// <param name="throttle">The debounce window before dispatching retained changes, or <see cref="TimeSpan.Zero"/>.</param>
    /// <param name="scheduler">The sequencer on which view updates execute.</param>
    /// <param name="onSourceChanged">Invoked on <paramref name="scheduler"/> when retained deltas are ready.</param>
    /// <returns>The active stream subscription.</returns>
    internal static IDisposable SubscribeChanges<T>(
        FilteredViewBufferState<T> state,
        TimeSpan throttle,
        ISequencer scheduler,
        Action onSourceChanged)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(state);
        ThrowHelper.ThrowIfNull(scheduler);
        ThrowHelper.ThrowIfNull(onSourceChanged);

        var updates = state.Source.Stream
            .ToChangeSets()
            .Map(changes => state.Changes.Capture(changes, state.Source.Version));
        if (throttle > TimeSpan.Zero)
        {
            updates = updates.Throttle(throttle);
        }

        return updates
            .ObserveOn(scheduler)
            .Subscribe(_ => onSourceChanged());
    }

    /// <summary>Marks a snapshot rebuild as pending and drains buffered updates under the specified predicate.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="state">The filtered view buffer state.</param>
    /// <param name="filter">The active filter predicate.</param>
    internal static void RequestRebuild<T>(FilteredViewBufferState<T> state, Func<T, bool> filter)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(state);
        ThrowHelper.ThrowIfNull(filter);

        state.MarkRebuildRequested();
        ApplyUpdates(state, filter);
    }

    /// <summary>Marks both a live-source reset and snapshot rebuild as pending, then drains buffered updates.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="state">The filtered view buffer state.</param>
    /// <param name="filter">The active filter predicate.</param>
    internal static void RefreshFromSource<T>(FilteredViewBufferState<T> state, Func<T, bool> filter)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(state);
        ThrowHelper.ThrowIfNull(filter);

        state.MarkRefreshFromSource();
        ApplyUpdates(state, filter);
    }

    /// <summary>Drains retained source deltas and deferred rebuild requests while preventing reentrant corruption.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="state">The filtered view buffer state.</param>
    /// <param name="filter">The active filter predicate.</param>
    internal static void ApplyUpdates<T>(FilteredViewBufferState<T> state, Func<T, bool> filter)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(state);
        ThrowHelper.ThrowIfNull(filter);

        if (!state.TryBeginRebuild())
        {
            return;
        }

        try
        {
            do
            {
                if (state.ConsumeRefreshFromSource())
                {
                    state.Changes.Reset(state.Source);
                }

                while (state.Changes.TryTake(out var changes))
                {
                    for (var i = 0; i < changes.Count; i++)
                    {
                        var change = changes[i];
                        state.Changes.Apply(change);
                        ProcessChange(state, change, filter);
                    }
                }

                if (state.ConsumeRebuildRequested())
                {
                    ReconcileSnapshot(state.FilteredItems, state.Changes.Items, filter);
                }
            }
            while (state.RebuildRequested || state.RefreshFromSource || state.Changes.HasPending);
        }
        finally
        {
            state.EndRebuild();
        }
    }

    /// <summary>Applies a single structural delta to the filtered items collection.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="state">The filtered view buffer state.</param>
    /// <param name="change">The delta to process.</param>
    /// <param name="filter">The active filter predicate.</param>
    internal static void ProcessChange<T>(
        FilteredViewBufferState<T> state,
        Change<T> change,
        Func<T, bool> filter)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(state);
        ThrowHelper.ThrowIfNull(filter);

        if (change.Reason is ChangeReason.Add)
        {
            if (filter(change.Current))
            {
                state.FilteredItems.Add(change.Current);
            }
        }
        else if (change.Reason is ChangeReason.Remove)
        {
            var index = ViewChangeBuffer<T>.FindIndex(state.FilteredItems, change.Current);
            if (index >= 0)
            {
                state.FilteredItems.RemoveAt(index);
            }
        }
        else if (change.Reason is ChangeReason.Update)
        {
            UpdateItem(state.FilteredItems, change, filter);
        }
        else if (change.Reason is ChangeReason.Clear)
        {
            state.FilteredItems.Clear();
        }
        else if (change.Reason is ChangeReason.Move or ChangeReason.Refresh)
        {
            ReconcileSnapshot(state.FilteredItems, state.Changes.Items, filter);
        }
    }

    /// <summary>Updates an item in place, inserts it, or removes it while preserving existing filtered order.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="filteredItems">The mutable filtered items collection.</param>
    /// <param name="change">The update delta.</param>
    /// <param name="filter">The active filter predicate.</param>
    internal static void UpdateItem<T>(
        ObservableCollection<T> filteredItems,
        Change<T> change,
        Func<T, bool> filter)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(filteredItems);
        ThrowHelper.ThrowIfNull(filter);

        var index = change.Previous is null ? -1 : ViewChangeBuffer<T>.FindIndex(filteredItems, change.Previous);
        var included = filter(change.Current);
        if (index < 0)
        {
            if (included)
            {
                filteredItems.Add(change.Current);
            }

            return;
        }

        if (!included)
        {
            filteredItems.RemoveAt(index);
            return;
        }

        filteredItems[index] = change.Current;
    }

    /// <summary>Reconciles <paramref name="filteredItems"/> to match <paramref name="sourceItems"/> filtered by <paramref name="filter"/>.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the view.</typeparam>
    /// <param name="filteredItems">The mutable filtered items collection.</param>
    /// <param name="sourceItems">The ordered source snapshot.</param>
    /// <param name="filter">The active filter predicate.</param>
    internal static void ReconcileSnapshot<T>(
        ObservableCollection<T> filteredItems,
        List<T> sourceItems,
        Func<T, bool> filter)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(filteredItems);
        ThrowHelper.ThrowIfNull(sourceItems);
        ThrowHelper.ThrowIfNull(filter);

        var index = 0;
        for (var i = 0; i < sourceItems.Count; i++)
        {
            var item = sourceItems[i];
            if (!filter(item))
            {
                continue;
            }

            if (index == filteredItems.Count)
            {
                filteredItems.Add(item);
            }
            else if (typeof(T).IsValueType
                ? !EqualityComparer<T>.Default.Equals(filteredItems[index], item)
                : !ReferenceEquals(filteredItems[index], item))
            {
                filteredItems[index] = item;
            }

            index++;
        }

        while (filteredItems.Count > index)
        {
            filteredItems.RemoveAt(filteredItems.Count - 1);
        }
    }
}
