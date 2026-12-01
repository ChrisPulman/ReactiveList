// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Creates per-item observables and counts how often they are subscribed and unsubscribed.</summary>
internal sealed class LiveQuerySubscriptionCounter
{
    /// <summary>The number of subscriptions made.</summary>
    private int _subscribed;

    /// <summary>The number of subscriptions disposed.</summary>
    private int _unsubscribed;

    /// <summary>Gets the number of subscriptions made.</summary>
    internal int Subscribed => Volatile.Read(ref _subscribed);

    /// <summary>Gets the number of subscriptions disposed.</summary>
    internal int Unsubscribed => Volatile.Read(ref _unsubscribed);

    /// <summary>Gets the number of subscriptions still active.</summary>
    internal int Active => Subscribed - Unsubscribed;

    /// <summary>Creates the counted observable of an item.</summary>
    /// <param name="row">The item.</param>
    /// <returns>An observable that emits the item's id when subscribed and counts its subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IObservable<int> Observe(LiveQueryRow row) =>
        Signal.Create<int>(observer =>
        {
            _ = Interlocked.Increment(ref _subscribed);
            observer.OnNext(row.Id);
            return Scope.Create(this, static counter => Interlocked.Increment(ref counter._unsubscribed));
        });
}
