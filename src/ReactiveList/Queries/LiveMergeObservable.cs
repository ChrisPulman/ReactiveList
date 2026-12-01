// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A cold observable that merges one observable per item a query includes.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
/// <typeparam name="TResult">The merged value type.</typeparam>
internal sealed class LiveMergeObservable<TRaw, T, TResult> : IObservable<TResult>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>The source.</summary>
    private readonly IReactiveSource<TRaw> _source;

    /// <summary>Creates and compares entries.</summary>
    private readonly LiveBinding<TRaw, T> _binding;

    /// <summary>Creates the observable of an item.</summary>
    private readonly Func<T, IObservable<TResult>> _selector;

    /// <summary>Initializes a new instance of the <see cref="LiveMergeObservable{TRaw, T, TResult}"/> class.</summary>
    /// <param name="source">The source.</param>
    /// <param name="binding">Creates and compares entries.</param>
    /// <param name="selector">Creates the observable of an item.</param>
    internal LiveMergeObservable(IReactiveSource<TRaw> source, LiveBinding<TRaw, T> binding, Func<T, IObservable<TResult>> selector)
    {
        _source = source;
        _binding = binding;
        _selector = selector;
    }

    /// <inheritdoc/>
    public IDisposable Subscribe(IObserver<TResult> observer)
    {
        ArgumentExceptionHelper.ThrowIfNull(observer);

        var subscription = new LiveMergeSubscription<TRaw, T, TResult>(observer, _source, _binding, _selector);
        subscription.Start(_source);
        return subscription;
    }
}
