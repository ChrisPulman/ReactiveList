// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif
/// <summary>Provides a reactive view over a <see cref="QuaternaryList{T}"/> filtered by dynamically changing secondary-index keys.</summary>
/// <typeparam name="T">The type of items in the list.</typeparam>
/// <typeparam name="TKey">The type of the secondary index key.</typeparam>
[System.Diagnostics.DebuggerDisplay("DynamicSecondaryIndexReactiveView: {Count}")]
public sealed class DynamicSecondaryIndexReactiveView<T, TKey> :
    IReadOnlyList<T>,
    INotifyCollectionChanged,
    INotifyPropertyChanged,
    IReactiveView<DynamicSecondaryIndexReactiveView<T, TKey>, T>
where T : notnull
where TKey : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>Contains the mutable state and subscriptions owned by this view.</summary>
    private readonly State _state;

    /// <summary>Initializes a new instance of the <see cref="DynamicSecondaryIndexReactiveView{T, TKey}"/> class.</summary>
    /// <param name="source">The source list to filter.</param>
    /// <param name="indexName">The name of the secondary index.</param>
    /// <param name="keysObservable">An observable of key arrays to filter by.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The throttle duration for updates. Zero disables throttling; updates still use the specified scheduler.</param>
    public DynamicSecondaryIndexReactiveView(
        QuaternaryList<T> source,
        string indexName,
        IObservable<TKey[]> keysObservable,
        ISequencer scheduler,
        TimeSpan throttle)
    {
        _state = new(source, indexName);
        ThrowHelper.ThrowIfNull(keysObservable);
        _state.Start(keysObservable, scheduler, throttle);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(_relays, this, _state.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _state.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets the number of items in the filtered view.</summary>
    public int Count => _state.Count;

    /// <summary>Gets the underlying read-only observable collection for UI binding.</summary>
    public ReadOnlyObservableCollection<T> Items => _state.Items;

    /// <summary>Gets the item at the specified index.</summary>
    /// <param name="index">The zero-based index of the item to get.</param>
    /// <returns>The item at the specified index.</returns>
    public T this[int index] => _state.GetItem(index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _state.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Forces a rebuild of the filtered view from the source.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _state.Refresh();

    /// <summary>Assigns the current collection of items to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the current read-only observable collection of items. Cannot be null.</param>
    /// <returns>The current instance of <see cref="DynamicSecondaryIndexReactiveView{T, TKey}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    public DynamicSecondaryIndexReactiveView<T, TKey> ToProperty(Action<ReadOnlyObservableCollection<T>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of items contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of items managed by this view.</param>
    /// <returns>The current <see cref="DynamicSecondaryIndexReactiveView{T, TKey}"/> instance.</returns>
    public DynamicSecondaryIndexReactiveView<T, TKey> ToProperty(out ReadOnlyObservableCollection<T> collection)
    {
        collection = Items;
        return this;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _state.Dispose();

    /// <summary>Owns the mutable data and subscriptions behind the public facade.</summary>
    private sealed class State : IDisposable
    {
        /// <summary>The indexed list whose changes feed this view.</summary>
        private readonly QuaternaryList<T> _source;

        /// <summary>The name of the secondary index queried by this view.</summary>
        private readonly string _indexName;

        /// <summary>The mutable collection backing the public read-only view.</summary>
        private readonly ObservableCollection<T> _filteredItems;

        /// <summary>The subscriptions owned by this view.</summary>
        private readonly MultipleDisposable _disposables = [];

        /// <summary>Serializes key changes and collection updates.</summary>
        private readonly Lock _lock = new();

        /// <summary>Publishes property-change notifications when subscribed.</summary>
        private readonly Signal<PropertyChangedEventArgs> _propertyChanges = new();

        /// <summary>The secondary-index keys currently included in the view.</summary>
        private HashSet<TKey> _currentKeys = [];

        /// <summary>Initializes a new instance of the <see cref="State"/> class.</summary>
        /// <param name="source">The source list to filter.</param>
        /// <param name="indexName">The name of the secondary index.</param>
        /// <exception cref="ArgumentNullException">Thrown when <c>source</c> or <c>indexName</c> is <see langword="null"/>.</exception>
        public State(QuaternaryList<T> source, string indexName)
        {
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(indexName);

            _source = source;
            _indexName = indexName;
            _filteredItems = [];
            CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(_filteredItems);
            Items = new(_filteredItems);
        }

        /// <summary>Gets the observable stream of collection-change notifications.</summary>
        public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

        /// <summary>Gets the observable stream of property-change notifications.</summary>
        public IObservable<PropertyChangedEventArgs> PropertyChanges => _propertyChanges;

        /// <summary>Gets the number of items currently in the filtered view.</summary>
        public int Count => _filteredItems.Count;

        /// <summary>Gets the read-only collection exposed by the facade.</summary>
        public ReadOnlyObservableCollection<T> Items { get; }

        /// <summary>Gets the item at the specified index.</summary>
        /// <param name="index">The zero-based index of the item to get.</param>
        /// <returns>The item at the specified index.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetItem(int index) => _filteredItems[index];

        /// <summary>Starts key and source subscriptions after this state is fully constructed.</summary>
        /// <param name="keysObservable">An observable of key arrays to filter by.</param>
        /// <param name="scheduler">The scheduler for dispatching source updates.</param>
        /// <param name="throttle">The throttle duration for source updates.</param>
        public void Start(
            IObservable<TKey[]> keysObservable,
            ISequencer scheduler,
            TimeSpan throttle)
        {
            var initial = ReactiveViewHelpers.ProbeInitialValue(keysObservable);
            _currentKeys = initial.Value?.ToHashSet() ?? [];
            RebuildView();

            var keyChanges = initial.HasValue ? keysObservable.Skip(1) : keysObservable;
            _ = keyChanges
                .Subscribe(OnKeysChanged)
                .DisposeWith(_disposables);

            _ = _source.Stream
                .ThrottleNotifications(throttle)
                .ObserveOn(scheduler)
                .Subscribe(OnSourceChanged)
                .DisposeWith(_disposables);
        }

        /// <summary>Gets an enumerator over the filtered items.</summary>
        /// <returns>An enumerator over the filtered items.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IEnumerator<T> GetEnumerator() => _filteredItems.GetEnumerator();

        /// <summary>Rebuilds the view from the current source state.</summary>
        public void Refresh()
        {
            lock (_lock)
            {
                RebuildView();
            }
        }

        /// <summary>Stops the key and source subscriptions.</summary>
        public void Dispose()
        {
            _disposables.Dispose();
            _propertyChanges.Dispose();
        }

        /// <summary>Handles a dynamic key change.</summary>
        /// <param name="keys">The keys now included in the view.</param>
        private void OnKeysChanged(TKey[] keys)
        {
            lock (_lock)
            {
                _currentKeys = keys?.ToHashSet() ?? [];
                RebuildView();
            }

            EmitCountChanged();
        }

        /// <summary>Handles source change notifications.</summary>
        /// <param name="notification">The notification value.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void OnSourceChanged(CacheNotify<T> notification)
        {
            lock (_lock)
            {
                if (notification.Action is CacheAction.Added)
                {
                    if (notification.Item is not null && ItemMatchesCurrentKeys(notification.Item))
                    {
                        _filteredItems.Add(notification.Item);
                    }
                }
                else if (notification.Action is CacheAction.Removed)
                {
                    if (notification.Item is not null)
                    {
                        _ = _filteredItems.Remove(notification.Item);
                    }
                }
                else if (notification.Action is CacheAction.Updated)
                {
                    UpdateItem(notification);
                }
                else if (notification.Action is CacheAction.Cleared)
                {
                    _filteredItems.Clear();
                }
                else if (CacheActionHelper.RequiresIndexRebuild(notification.Action))
                {
                    RebuildView();
                }
            }

            EmitCountChanged();
        }

        /// <summary>Emits a count property-changed notification when the facade has subscribers.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void EmitCountChanged()
        {
            if (_propertyChanges.HasObservers)
            {
                _propertyChanges.OnNext(new(nameof(Count)));
            }
        }

        /// <summary>Updates an item and its membership in the current secondary-index view.</summary>
        /// <param name="notification">The update notification to apply.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void UpdateItem(CacheNotify<T> notification)
        {
            var current = notification.Item;
            if (current is null)
            {
                return;
            }

            var previous = notification.Previous;
            var existingIndex = previous is null
                ? _filteredItems.IndexOf(current)
                : _filteredItems.IndexOf(previous);
            var shouldBeInView = ItemMatchesCurrentKeys(current);

            if (existingIndex < 0)
            {
                if (!shouldBeInView)
                {
                    return;
                }

                _filteredItems.Add(current);
                return;
            }

            if (!shouldBeInView)
            {
                _filteredItems.RemoveAt(existingIndex);
                return;
            }

            _filteredItems[existingIndex] = current;
        }

        /// <summary>Rebuilds the view from the current source state.</summary>
        private void RebuildView()
        {
            _filteredItems.Clear();

            foreach (var key in _currentKeys)
            {
                foreach (var item in _source.GetItemsBySecondaryIndex(_indexName, key))
                {
                    // Avoid duplicates if the same item matches multiple keys.
                    if (!_filteredItems.Contains(item))
                    {
                        _filteredItems.Add(item);
                    }
                }
            }
        }

        /// <summary>Determines whether an item matches any current secondary-index key.</summary>
        /// <param name="item">The item to test.</param>
        /// <returns><see langword="true"/> when the item matches a current key; otherwise, <see langword="false"/>.</returns>
        private bool ItemMatchesCurrentKeys(T item)
        {
            foreach (var key in _currentKeys)
            {
                if (_source.ItemMatchesSecondaryIndex(_indexName, item, key))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
