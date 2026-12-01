// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Core;
#else
namespace ReactiveList.Core;
#endif

/// <summary>Represents a group of items with a key for use in grouped views.</summary>
/// <typeparam name="TKey">The type of the grouping key.</typeparam>
/// <typeparam name="T">The type of elements in the group.</typeparam>
[System.Diagnostics.DebuggerDisplay("ReactiveGroup: {Key}")]
public sealed class ReactiveGroup<TKey, T> : IGrouping<TKey, T>, INotifyCollectionChanged, INotifyPropertyChanged
    where TKey : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The mutable items backing this group.</summary>
    private readonly ObservableCollection<T> _items;

    /// <summary>Cold observable forwarding collection-change events while subscribed.</summary>
    private readonly IObservable<NotifyCollectionChangedEventArgs> _collectionChanges;

    /// <summary>Cold observable forwarding Count and Item[] property-change events while subscribed.</summary>
    private readonly IObservable<PropertyChangedEventArgs> _propertyChanges;

    /// <summary>Initializes a new instance of the <see cref="ReactiveGroup{TKey, T}"/> class.</summary>
    /// <param name="key">The group key.</param>
    /// <param name="items">The items in the group.</param>
    public ReactiveGroup(TKey key, ObservableCollection<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        Key = key;
        _items = items;
        Items = new(items);
        _collectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(items);
        _propertyChanges = FacadeNotificationHelper.ObserveCollectionPropertyChanges(items);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(_relays, this, _collectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _propertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets the group key.</summary>
    public TKey Key { get; }

    /// <summary>Gets the number of items in the group.</summary>
    public int Count => _items.Count;

    /// <summary>Gets the items in the group for UI binding.</summary>
    public ReadOnlyObservableCollection<T> Items { get; }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
