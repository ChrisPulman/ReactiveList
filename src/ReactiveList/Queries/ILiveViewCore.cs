// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The engine behind a <see cref="LiveView{T}"/>.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal interface ILiveViewCore<T> : IDisposable
    where T : notnull
{
    /// <summary>Gets the read-only items.</summary>
    ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the output collection with synchronized storage reads.</summary>
    BatchObservableCollection<T> Storage { get; }

    /// <summary>Gets or sets the number of changes above which one operation raises a single reset instead of one notification per change.</summary>
    int ResetLimit { get; set; }

    /// <summary>Gets the observable stream of collection-change notifications.</summary>
    IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    IObservable<PropertyChangedEventArgs> PropertyChanges { get; }

    /// <summary>Rebuilds the items from the source on the calling thread.</summary>
    void Refresh();
}
