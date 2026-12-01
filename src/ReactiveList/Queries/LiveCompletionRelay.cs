// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Passes a source stream on to its projection and tells the query when the source ends.</summary>
/// <typeparam name="T">The source item type.</typeparam>
/// <param name="Downstream">The projection's observer.</param>
/// <param name="Completed">Called after the source completed.</param>
internal sealed record LiveCompletionRelay<T>(IObserver<CacheNotify<T>> Downstream, Action Completed) : IObserver<CacheNotify<T>>
    where T : notnull
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(CacheNotify<T> value) => Downstream.OnNext(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => Downstream.OnError(error);

    /// <inheritdoc/>
    public void OnCompleted()
    {
        Downstream.OnCompleted();
        Completed();
    }
}
