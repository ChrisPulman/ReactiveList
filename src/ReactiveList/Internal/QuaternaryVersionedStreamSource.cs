// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>The observable of versioned change notifications for one sharded collection.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <typeparam name="TValue">The secondary index value type.</typeparam>
/// <param name="state">The state of the collection that publishes the notifications.</param>
[System.Diagnostics.DebuggerDisplay("QuaternaryVersionedStreamSource")]
internal sealed class QuaternaryVersionedStreamSource<TItem, TValue>(QuaternaryState<TItem, TValue> state) : IObservable<VersionedNotification<TItem>>
    where TItem : notnull
{
    /// <inheritdoc/>
    public IDisposable Subscribe(IObserver<VersionedNotification<TItem>> observer)
    {
        ArgumentExceptionHelper.ThrowIfNull(observer);

        if (Volatile.Read(ref state.Disposed) != 0 || !QuaternaryEvents.EnsureEventProcessorStarted(state))
        {
            observer.OnCompleted();
            return Scope.Empty;
        }

        return QuaternaryEvents.Attach(state, observer, Volatile.Read(ref state.VersionedPipeline)!);
    }
}
