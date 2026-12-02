// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Subscribes observers to a collection's signals while tolerating disposal of the collection.</summary>
internal static class SignalSubscription
{
    /// <summary>Subscribes to a signal, treating a failure caused by disposal of the collection as the end of the stream.</summary>
    /// <typeparam name="TMessage">The notification type.</typeparam>
    /// <param name="source">The signal to subscribe to.</param>
    /// <param name="observer">The subscriber.</param>
    /// <param name="disposed">The collection's disposal flag.</param>
    /// <returns>The subscription, or <see langword="null"/> when disposal completed the signal before the subscriber attached.</returns>
    internal static IDisposable? TrySubscribe<TMessage>(IObservable<TMessage> source, IObserver<TMessage> observer, ref int disposed)
    {
        try
        {
            return source.Subscribe(observer);
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref disposed) != 0)
        {
            return null;
        }
    }
}
