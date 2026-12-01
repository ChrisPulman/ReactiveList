// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides stateless helpers shared across reactive view facades and view factory extensions.</summary>
internal static class ReactiveViewHelpers
{
    /// <summary>Validates view factory arguments and resolves the effective sequencer and throttle window.</summary>
    /// <typeparam name="TSource">The source collection type.</typeparam>
    /// <typeparam name="TArgument">The required selector, comparer, or filter argument type.</typeparam>
    /// <param name="source">The source collection.</param>
    /// <param name="argument">The required view configuration argument.</param>
    /// <param name="scheduler">The optional sequencer, or <see langword="null"/> to use the current-thread scheduler.</param>
    /// <param name="throttleMs">The throttle interval in milliseconds.</param>
    /// <param name="sourceParamName">The parameter name reported if <paramref name="source"/> is <see langword="null"/>.</param>
    /// <param name="argumentParamName">The parameter name reported if <paramref name="argument"/> is <see langword="null"/>.</param>
    /// <returns>The resolved dispatch options.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ViewDispatchOptions ResolveListViewOptions<TSource, TArgument>(
        TSource? source,
        TArgument? argument,
        ISequencer? scheduler,
        int throttleMs,
        [CallerArgumentExpression(nameof(source))] string? sourceParamName = null,
        [CallerArgumentExpression(nameof(argument))] string? argumentParamName = null)
        where TSource : class
        where TArgument : class
    {
        ThrowHelper.ThrowIfNull(source, sourceParamName);
        ThrowHelper.ThrowIfNull(argument, argumentParamName);

        return new(scheduler ?? ReactiveListScheduler.CurrentThread, TimeSpan.FromMilliseconds(throttleMs));
    }

    /// <summary>Probes an observable sequence for a synchronous initial emission and disposes the temporary subscription.</summary>
    /// <typeparam name="T">The observed element type.</typeparam>
    /// <param name="source">The observable sequence to probe.</param>
    /// <returns>An <see cref="InitialEmission{T}"/> describing whether an initial value was captured.</returns>
    internal static InitialEmission<T> ProbeInitialValue<T>(IObservable<T> source)
    {
        ThrowHelper.ThrowIfNull(source);

        var hasValue = false;
        T? captured = default;
        using var subscription = source.Subscribe(
            next =>
            {
                if (hasValue)
                {
                    return;
                }

                captured = next;
                hasValue = true;
            },
            static _ => { });

        return new(hasValue, captured);
    }

    /// <summary>Assigns a view's read-only items collection through a setter action and returns the view for chaining.</summary>
    /// <typeparam name="TView">The reactive view facade type.</typeparam>
    /// <typeparam name="TItem">The item type exposed by the view.</typeparam>
    /// <param name="view">The view instance to return.</param>
    /// <param name="items">The read-only items collection exposed by <paramref name="view"/>.</param>
    /// <param name="propertySetter">The callback that stores <paramref name="items"/>.</param>
    /// <returns>The <paramref name="view"/> instance.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static TView BindToProperty<TView, TItem>(
        TView view,
        ReadOnlyObservableCollection<TItem> items,
        Action<ReadOnlyObservableCollection<TItem>> propertySetter)
    {
        ThrowHelper.ThrowIfNull(propertySetter);

        propertySetter(items);
        return view;
    }

    /// <summary>Subscribes to source change sets with optional throttling and sequencer observation.</summary>
    /// <typeparam name="T">The non-nullable element type carried by the list.</typeparam>
    /// <param name="source">The reactive source list.</param>
    /// <param name="throttle">The throttle duration, or <see cref="TimeSpan.Zero"/> to disable throttling.</param>
    /// <param name="scheduler">The sequencer on which change sets are observed.</param>
    /// <param name="onNext">The callback invoked for each observed change set.</param>
    /// <returns>The active subscription.</returns>
    internal static IDisposable SubscribeChangeSets<T>(
        IReactiveList<T> source,
        TimeSpan throttle,
        ISequencer scheduler,
        Action<ChangeSet<T>> onNext)
        where T : notnull
    {
        ThrowHelper.ThrowIfNull(source);
        ThrowHelper.ThrowIfNull(scheduler);
        ThrowHelper.ThrowIfNull(onNext);

        var updates = source.Stream.ToChangeSets();
        if (throttle != TimeSpan.Zero)
        {
            updates = updates.Throttle(throttle);
        }

        return updates
            .ObserveOn(scheduler)
            .Subscribe(onNext);
    }

    /// <summary>Appends an item to <paramref name="target"/> when it is non-null and satisfies <paramref name="filter"/>.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the collection.</typeparam>
    /// <param name="target">The mutable target collection.</param>
    /// <param name="item">The candidate item.</param>
    /// <param name="filter">The membership predicate.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddMatchingItem<T>(
        ObservableCollection<T> target,
        T? item,
        Func<T, bool> filter)
        where T : notnull
    {
        if (item is null || !filter(item))
        {
            return;
        }

        target.Add(item);
    }

    /// <summary>Appends every item from <paramref name="batch"/> that satisfies <paramref name="filter"/>.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the collection.</typeparam>
    /// <param name="target">The mutable target collection.</param>
    /// <param name="batch">The optional pooled batch of candidate items.</param>
    /// <param name="filter">The membership predicate.</param>
    internal static void AddMatchingBatch<T>(
        ObservableCollection<T> target,
        PooledBatch<T>? batch,
        Func<T, bool> filter)
        where T : notnull
    {
        if (batch is null)
        {
            return;
        }

        for (var i = 0; i < batch.Count; i++)
        {
            AddMatchingItem(target, batch.Items[i], filter);
        }
    }

    /// <summary>Removes every item present in <paramref name="batch"/> from <paramref name="target"/>.</summary>
    /// <typeparam name="T">The non-nullable element type stored in the collection.</typeparam>
    /// <param name="target">The mutable target collection.</param>
    /// <param name="batch">The optional pooled batch of removed items.</param>
    internal static void RemoveBatch<T>(
        ObservableCollection<T> target,
        PooledBatch<T>? batch)
        where T : notnull
    {
        if (batch is null)
        {
            return;
        }

        for (var i = 0; i < batch.Count; i++)
        {
            _ = target.Remove(batch.Items[i]);
        }
    }
}
