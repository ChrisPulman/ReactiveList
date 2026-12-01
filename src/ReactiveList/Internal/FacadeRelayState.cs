// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Holds lazy notification relays and observable subscriptions for a public view or group facade.</summary>
internal sealed record FacadeRelayState
{
    /// <summary>Synchronizes subscription mutations and source stream hook transitions.</summary>
    private readonly Lock _gate = new();

    /// <summary>Relays collection notifications while subscribers are attached.</summary>
    private TypedNotificationRelay<NotifyCollectionChangedEventArgs, NotifyCollectionChangedEventHandler>? _collectionRelay;

    /// <summary>Holds the active subscription to the inner collection-change observable.</summary>
    private IDisposable? _collectionSubscription;

    /// <summary>Relays property notifications while subscribers are attached.</summary>
    private TypedNotificationRelay<PropertyChangedEventArgs, PropertyChangedEventHandler>? _propertyRelay;

    /// <summary>Holds the active subscription to the inner property-change observable.</summary>
    private IDisposable? _propertySubscription;

    /// <summary>Gets a value indicating whether an active collection-change source subscription is currently attached.</summary>
    internal bool HasCollectionSubscription => HasSubscription(ref _collectionSubscription);

    /// <summary>Gets a value indicating whether an active property-change source subscription is currently attached.</summary>
    internal bool HasPropertySubscription => HasSubscription(ref _propertySubscription);

    /// <summary>Registers a collection-changed handler and subscribes to <paramref name="source"/> on first handler.</summary>
    /// <param name="facade">The public facade instance reported as the sender on relayed events.</param>
    /// <param name="source">The inner collection-change observable stream.</param>
    /// <param name="handler">The handler to add, or <see langword="null"/> for a no-op.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddCollectionHandler(
        object facade,
        IObservable<NotifyCollectionChangedEventArgs> source,
        NotifyCollectionChangedEventHandler? handler) =>
        AddHandler(
            facade,
            source,
            handler,
            static (registered, sender, eventArgs) => registered(sender, eventArgs),
            ref _collectionRelay,
            ref _collectionSubscription);

    /// <summary>Unregisters a collection-changed handler and disposes the source subscription after the last handler leaves.</summary>
    /// <param name="handler">The handler to remove, or <see langword="null"/> for a no-op.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RemoveCollectionHandler(NotifyCollectionChangedEventHandler? handler) =>
        RemoveHandler(handler, _collectionRelay, ref _collectionSubscription);

    /// <summary>Registers a property-changed handler and subscribes to <paramref name="source"/> on first handler.</summary>
    /// <param name="facade">The public facade instance reported as the sender on relayed events.</param>
    /// <param name="source">The inner property-change observable stream.</param>
    /// <param name="handler">The handler to add, or <see langword="null"/> for a no-op.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddPropertyHandler(
        object facade,
        IObservable<PropertyChangedEventArgs> source,
        PropertyChangedEventHandler? handler) =>
        AddHandler(
            facade,
            source,
            handler,
            static (registered, sender, eventArgs) => registered(sender, eventArgs),
            ref _propertyRelay,
            ref _propertySubscription);

    /// <summary>Unregisters a property-changed handler and disposes the source subscription after the last handler leaves.</summary>
    /// <param name="handler">The handler to remove, or <see langword="null"/> for a no-op.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RemovePropertyHandler(PropertyChangedEventHandler? handler) =>
        RemoveHandler(handler, _propertyRelay, ref _propertySubscription);

    /// <summary>Checks whether a subscription slot is populated under the state lock.</summary>
    /// <param name="subscription">The subscription slot to inspect.</param>
    /// <returns><see langword="true"/> when a subscription is active; otherwise, <see langword="false"/>.</returns>
    private bool HasSubscription(ref IDisposable? subscription)
    {
        lock (_gate)
        {
            return subscription is not null;
        }
    }

    /// <summary>Adds a typed handler and starts the observable subscription on transition from zero handlers.</summary>
    /// <typeparam name="TEventArgs">The notification payload type.</typeparam>
    /// <typeparam name="THandler">The event delegate type.</typeparam>
    /// <param name="facade">The public facade reported as the event sender.</param>
    /// <param name="source">The inner observable stream.</param>
    /// <param name="handler">The handler to add.</param>
    /// <param name="invoker">Invokes the registered event delegate.</param>
    /// <param name="relaySlot">The relay slot to lazily initialize.</param>
    /// <param name="subscriptionSlot">The subscription slot populated on first handler.</param>
    private void AddHandler<TEventArgs, THandler>(
        object facade,
        IObservable<TEventArgs> source,
        THandler? handler,
        Action<THandler, object?, TEventArgs> invoker,
        ref TypedNotificationRelay<TEventArgs, THandler>? relaySlot,
        ref IDisposable? subscriptionSlot)
        where TEventArgs : EventArgs
        where THandler : Delegate
    {
        ArgumentExceptionHelper.ThrowIfNull(facade);
        ArgumentExceptionHelper.ThrowIfNull(source);

        if (handler is null)
        {
            return;
        }

        lock (_gate)
        {
            var relay = relaySlot ??= new(facade, invoker);
            if (relay.Add(handler))
            {
                subscriptionSlot = source.Subscribe(relay.Dispatch);
            }
        }
    }

    /// <summary>Removes a typed handler and disposes the observable subscription after the final handler leaves.</summary>
    /// <typeparam name="TEventArgs">The notification payload type.</typeparam>
    /// <typeparam name="THandler">The event delegate type.</typeparam>
    /// <param name="handler">The handler to remove.</param>
    /// <param name="relay">The active relay, if any.</param>
    /// <param name="subscriptionSlot">The subscription slot cleared when the relay empties.</param>
    private void RemoveHandler<TEventArgs, THandler>(
        THandler? handler,
        TypedNotificationRelay<TEventArgs, THandler>? relay,
        ref IDisposable? subscriptionSlot)
        where TEventArgs : EventArgs
        where THandler : Delegate
    {
        if (handler is null)
        {
            return;
        }

        lock (_gate)
        {
            if (relay is not null && relay.Remove(handler))
            {
                subscriptionSlot?.Dispose();
                subscriptionSlot = null;
            }
        }
    }
}
