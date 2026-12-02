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
    /// <summary>Checks a batch reset limit a caller assigns to a view.</summary>
    /// <param name="value">The assigned limit.</param>
    /// <returns>The limit.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CheckedResetLimit(int value)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(value);
        return value;
    }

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
        ArgumentExceptionHelper.ThrowIfNull(source, sourceParamName);
        ArgumentExceptionHelper.ThrowIfNull(argument, argumentParamName);

        return new(scheduler ?? ReactiveListScheduler.CurrentThread, TimeSpan.FromMilliseconds(throttleMs));
    }

    /// <summary>Probes an observable sequence for a synchronous initial emission and disposes the temporary subscription.</summary>
    /// <typeparam name="T">The observed element type.</typeparam>
    /// <param name="source">The observable sequence to probe.</param>
    /// <returns>An <see cref="InitialEmission{T}"/> describing whether an initial value was captured.</returns>
    internal static InitialEmission<T> ProbeInitialValue<T>(IObservable<T> source)
    {
        ArgumentExceptionHelper.ThrowIfNull(source);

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
        ArgumentExceptionHelper.ThrowIfNull(propertySetter);

        propertySetter(items);
        return view;
    }

    /// <summary>Creates the property-change signal of a view, or returns the one another thread installed first.</summary>
    /// <param name="slot">The field that holds the signal.</param>
    /// <param name="disposed">The disposal flag of the view, non-zero once disposed.</param>
    /// <returns>The signal in the slot.</returns>
    internal static Signal<PropertyChangedEventArgs> CreateSignal(ref Signal<PropertyChangedEventArgs>? slot, ref int disposed)
    {
        Signal<PropertyChangedEventArgs> created = new();
        if (Interlocked.CompareExchange(ref slot, created, null) is { } existing)
        {
            created.Dispose();
            return existing;
        }

        // A signal created after disposal is disposed at once, the way a signal that was disposed with the view behaves.
        if (Volatile.Read(ref disposed) != 0)
        {
            created.Dispose();
        }

        return created;
    }

    /// <summary>Publishes a property change to the observers of a view, tolerating a disposal that races with the publication.</summary>
    /// <param name="signal">The signal that has observers.</param>
    /// <param name="gate">The gate that disposal closes; the publication runs inside it, so disposal waits for it.</param>
    /// <param name="args">The change to publish.</param>
    /// <param name="disposed">The disposal flag of the view, non-zero once disposed.</param>
    internal static void PublishChange(Signal<PropertyChangedEventArgs> signal, DisposalGate gate, PropertyChangedEventArgs args, ref int disposed)
    {
        if (!gate.TryEnter())
        {
            return;
        }

        try
        {
            if (signal.HasObservers)
            {
                signal.OnNext(args);
            }
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref disposed) != 0)
        {
            // The view was disposed while this drain was publishing, so nobody is listening any more.
        }
        finally
        {
            gate.Exit();
        }
    }
}
