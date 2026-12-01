// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Turns the events of an existing view into observables.</summary>
internal static class LiveEventObservables
{
    /// <summary>Observes the collection-change event of a view while subscribed.</summary>
    /// <param name="collection">The view.</param>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IObservable<NotifyCollectionChangedEventArgs> Collection(INotifyCollectionChanged collection) =>
        Signal.Create<NotifyCollectionChangedEventArgs>(observer =>
        {
            NotifyCollectionChangedEventHandler handler = (_, args) => observer.OnNext(args);
            collection.CollectionChanged += handler;
            return Scope.Create((collection, handler), static state => state.collection.CollectionChanged -= state.handler);
        });

    /// <summary>Observes the property-change event of a view while subscribed.</summary>
    /// <param name="properties">The view.</param>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IObservable<PropertyChangedEventArgs> Property(INotifyPropertyChanged properties) =>
        Signal.Create<PropertyChangedEventArgs>(observer =>
        {
            PropertyChangedEventHandler handler = (_, args) => observer.OnNext(args);
            properties.PropertyChanged += handler;
            return Scope.Create((properties, handler), static state => state.properties.PropertyChanged -= state.handler);
        });
}
