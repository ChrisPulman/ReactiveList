// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Bridges observable inner-state streams onto public <see cref="INotifyCollectionChanged"/> and <see cref="INotifyPropertyChanged"/> facades.</summary>
internal static class FacadeNotificationHelper
{
    /// <summary>The shared event args for a change of <c>Count</c>.</summary>
    private static readonly PropertyChangedEventArgs CountChangedArgs = new("Count");

    /// <summary>The shared event args for a change of the indexer.</summary>
    private static readonly PropertyChangedEventArgs IndexerChangedArgs = new("Item[]");

    /// <summary>Creates a cold observable that forwards <see cref="ObservableCollection{T}.CollectionChanged"/> while subscribed.</summary>
    /// <typeparam name="T">The item type in <paramref name="collection"/>.</typeparam>
    /// <param name="collection">The observable collection to observe.</param>
    /// <returns>An observable sequence of collection-change event arguments.</returns>
    internal static IObservable<NotifyCollectionChangedEventArgs> ObserveCollectionChanges<T>(ObservableCollection<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        return Signal.Create<NotifyCollectionChangedEventArgs>(observer =>
        {
            NotifyCollectionChangedEventHandler typedHandler = (_, args) => observer.OnNext(args);
            collection.CollectionChanged += typedHandler;
            return Scope.Create(
                new CollectionSubscriptionState<T>(collection, typedHandler),
                static s => s.Collection.CollectionChanged -= s.Handler);
        });
    }

    /// <summary>Creates a cold observable that emits <c>Count</c> and <c>Item[]</c> property changes whenever <paramref name="collection"/> mutates.</summary>
    /// <typeparam name="T">The item type in <paramref name="collection"/>.</typeparam>
    /// <param name="collection">The observable collection to observe.</param>
    /// <returns>An observable sequence of property-change event arguments.</returns>
    internal static IObservable<PropertyChangedEventArgs> ObserveCollectionPropertyChanges<T>(ObservableCollection<T> collection)
    {
        ArgumentExceptionHelper.ThrowIfNull(collection);

        return Signal.Create<PropertyChangedEventArgs>(observer =>
        {
            NotifyCollectionChangedEventHandler typedHandler = (_, _) =>
            {
                observer.OnNext(CountChangedArgs);
                observer.OnNext(IndexerChangedArgs);
            };
            collection.CollectionChanged += typedHandler;
            return Scope.Create(
                new CollectionSubscriptionState<T>(collection, typedHandler),
                static s => s.Collection.CollectionChanged -= s.Handler);
        });
    }

    /// <summary>Adds a collection-changed handler to <paramref name="state"/> backed by <paramref name="source"/>.</summary>
    /// <param name="state">The facade relay state.</param>
    /// <param name="facade">The public facade instance reported as the sender on relayed events.</param>
    /// <param name="source">The observable stream of collection-change notifications.</param>
    /// <param name="handler">The handler to add, or <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddCollectionChanged(
        FacadeRelayState state,
        object facade,
        IObservable<NotifyCollectionChangedEventArgs> source,
        NotifyCollectionChangedEventHandler? handler)
    {
        ArgumentExceptionHelper.ThrowIfNull(state);
        state.AddCollectionHandler(facade, source, handler);
    }

    /// <summary>Adds a collection-changed handler to a relay state that is created on the first handler, so a facade nobody listens to never allocates one.</summary>
    /// <param name="state">The facade's relay state slot.</param>
    /// <param name="facade">The public facade instance reported as the sender on relayed events.</param>
    /// <param name="source">The observable stream of collection-change notifications.</param>
    /// <param name="handler">The handler to add, or <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddCollectionChanged(
        ref FacadeRelayState? state,
        object facade,
        IObservable<NotifyCollectionChangedEventArgs> source,
        NotifyCollectionChangedEventHandler? handler) =>
        (Volatile.Read(ref state) ?? CreateState(ref state)).AddCollectionHandler(facade, source, handler);

    /// <summary>Removes a collection-changed handler from <paramref name="state"/>.</summary>
    /// <param name="state">The facade relay state.</param>
    /// <param name="handler">The handler to remove, or <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RemoveCollectionChanged(
        FacadeRelayState? state,
        NotifyCollectionChangedEventHandler? handler) =>
        state?.RemoveCollectionHandler(handler);

    /// <summary>Adds a property-changed handler to <paramref name="state"/> backed by <paramref name="source"/>.</summary>
    /// <param name="state">The facade relay state.</param>
    /// <param name="facade">The public facade instance reported as the sender on relayed events.</param>
    /// <param name="source">The observable stream of property-change notifications.</param>
    /// <param name="handler">The handler to add, or <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddPropertyChanged(
        FacadeRelayState state,
        object facade,
        IObservable<PropertyChangedEventArgs> source,
        PropertyChangedEventHandler? handler)
    {
        ArgumentExceptionHelper.ThrowIfNull(state);
        state.AddPropertyHandler(facade, source, handler);
    }

    /// <summary>Adds a property-changed handler to a relay state that is created on the first handler, so a facade nobody listens to never allocates one.</summary>
    /// <param name="state">The facade's relay state slot.</param>
    /// <param name="facade">The public facade instance reported as the sender on relayed events.</param>
    /// <param name="source">The observable stream of property-change notifications.</param>
    /// <param name="handler">The handler to add, or <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddPropertyChanged(
        ref FacadeRelayState? state,
        object facade,
        IObservable<PropertyChangedEventArgs> source,
        PropertyChangedEventHandler? handler) =>
        (Volatile.Read(ref state) ?? CreateState(ref state)).AddPropertyHandler(facade, source, handler);

    /// <summary>Removes a property-changed handler from <paramref name="state"/>.</summary>
    /// <param name="state">The facade relay state.</param>
    /// <param name="handler">The handler to remove, or <see langword="null"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RemovePropertyChanged(
        FacadeRelayState? state,
        PropertyChangedEventHandler? handler) =>
        state?.RemovePropertyHandler(handler);

    /// <summary>Creates the relay state for a slot, or returns the one another thread stored first.</summary>
    /// <param name="slot">The relay state slot.</param>
    /// <returns>The relay state.</returns>
    private static FacadeRelayState CreateState(ref FacadeRelayState? slot)
    {
        FacadeRelayState created = new();
        return Interlocked.CompareExchange(ref slot, created, null) ?? created;
    }

    /// <summary>Carries an observable collection and registered handler for deterministic unsubscription.</summary>
    /// <typeparam name="T">The collection element type.</typeparam>
    /// <param name="Collection">The observed collection.</param>
    /// <param name="Handler">The attached handler to remove on disposal.</param>
    private readonly record struct CollectionSubscriptionState<T>(
        ObservableCollection<T> Collection,
        NotifyCollectionChangedEventHandler Handler);
}
