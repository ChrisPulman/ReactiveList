// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Builds observables that count how often they are subscribed and unsubscribed, with several ways to end or interrupt a subscription.</summary>
internal sealed class LiveQuerySubscriptionCounter
{
    /// <summary>The signals tests use to drive an item's observable.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, Signal<int>> _controls = new();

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
            return CountedScope();
        });

    /// <summary>Creates the counted observable of an item that fails as soon as it is subscribed.</summary>
    /// <param name="row">The item.</param>
    /// <returns>An observable that fails when subscribed and counts its subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IObservable<int> ObserveFailing(LiveQueryRow row) =>
        Signal.Create<int>(observer =>
        {
            _ = Interlocked.Increment(ref _subscribed);
            observer.OnError(new InvalidOperationException($"Item {row.Id} failed."));
            return CountedScope();
        });

    /// <summary>Creates the counted observable of an item that emits and completes as soon as it is subscribed.</summary>
    /// <param name="row">The item.</param>
    /// <returns>An observable that completes when subscribed and counts its subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IObservable<int> ObserveCompleting(LiveQueryRow row) =>
        Signal.Create<int>(observer =>
        {
            _ = Interlocked.Increment(ref _subscribed);
            observer.OnNext(row.Id);
            observer.OnCompleted();
            return CountedScope();
        });

    /// <summary>Creates the counted observable of an item that runs a callback while it is being subscribed.</summary>
    /// <param name="row">The item.</param>
    /// <param name="whileSubscribing">The callback, which runs after the subscription was counted and the item's id was emitted.</param>
    /// <returns>An observable that runs the callback when subscribed and counts its subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IObservable<int> ObserveWith(LiveQueryRow row, Action<LiveQueryRow> whileSubscribing) =>
        Signal.Create<int>(observer =>
        {
            _ = Interlocked.Increment(ref _subscribed);
            observer.OnNext(row.Id);
            whileSubscribing(row);
            return CountedScope();
        });

    /// <summary>Creates the counted observable of an item that emits, fails or completes when a test drives its signal.</summary>
    /// <param name="row">The item.</param>
    /// <returns>An observable that follows <see cref="ControlFor(int)"/> and counts its subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IObservable<int> ObserveControlled(LiveQueryRow row) =>
        Signal.Create<int>(observer =>
        {
            _ = Interlocked.Increment(ref _subscribed);
            var inner = ControlFor(row.Id).Subscribe(observer);
            return Scope.Create((inner, this), static state =>
            {
                state.inner.Dispose();
                _ = Interlocked.Increment(ref state.Item2._unsubscribed);
            });
        });

    /// <summary>Gets the signal that drives the controlled observable of an item.</summary>
    /// <param name="id">The identity of the item.</param>
    /// <returns>The signal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Signal<int> ControlFor(int id) => _controls.GetOrAdd(id, static _ => new());

    /// <summary>Creates the disposable that counts the disposal of a subscription.</summary>
    /// <returns>The disposable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private IDisposable CountedScope() => Scope.Create(this, static counter => Interlocked.Increment(ref counter._unsubscribed));
}
