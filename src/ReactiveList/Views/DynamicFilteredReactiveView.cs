// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif
/// <summary>Provides a dynamically filtered view over an <see cref="IReactiveList{T}"/> that updates on source or predicate changes.</summary>
/// <typeparam name="T">The type of elements in the view.</typeparam>
[System.Diagnostics.DebuggerDisplay("DynamicFilteredReactiveView: {Count}")]
public sealed class DynamicFilteredReactiveView<T> : IReadOnlyList<T>, INotifyCollectionChanged, INotifyPropertyChanged, IReactiveView<DynamicFilteredReactiveView<T>, T>
where T : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>Contains the mutable state and subscriptions owned by this view.</summary>
    private readonly State _state;

    /// <summary>Initializes a new instance of the <see cref="DynamicFilteredReactiveView{T}"/> class.</summary>
    /// <param name="source">The source reactive list to filter.</param>
    /// <param name="filterObservable">An observable that emits filter predicates.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The quiet period for predicate changes and retained source updates; zero dispatches without debounce.</param>
    /// <exception cref="ArgumentNullException">Thrown when <c>filterObservable is null</c>.</exception>
    public DynamicFilteredReactiveView(
        IReactiveList<T> source,
        IObservable<Func<T, bool>> filterObservable,
        ISequencer scheduler,
        TimeSpan throttle)
    {
        _state = new(source);
        ThrowHelper.ThrowIfNull(filterObservable);
        _state.Start(filterObservable, scheduler, throttle);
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

    /// <summary>Forces a rebuild of the filtered view from the source using the current filter.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _state.Refresh();

    /// <summary>Assigns the current collection of items to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the current read-only observable collection of items. Cannot be null.</param>
    /// <returns>The current instance of <see cref="DynamicFilteredReactiveView{T}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    public DynamicFilteredReactiveView<T> ToProperty(Action<ReadOnlyObservableCollection<T>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of items contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of items managed by this view.</param>
    /// <returns>The current <see cref="DynamicFilteredReactiveView{T}"/> instance.</returns>
    public DynamicFilteredReactiveView<T> ToProperty(out ReadOnlyObservableCollection<T> collection)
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
        /// <summary>The subscriptions owned by this view.</summary>
        private readonly MultipleDisposable _disposables = [];

        /// <summary>Serializes filter changes and collection updates.</summary>
        private readonly Lock _lock = new();

        /// <summary>The buffered reconciliation state shared with <see cref="FilteredViewReconciler"/>.</summary>
        private readonly FilteredViewBufferState<T> _buffer;

        /// <summary>Publishes property-change notifications when subscribed.</summary>
        private readonly Signal<PropertyChangedEventArgs> _propertyChanges = new();

        /// <summary>The predicate currently applied to source items.</summary>
        private Func<T, bool> _currentFilter = static _ => true;

        /// <summary>Initializes a new instance of the <see cref="State"/> class.</summary>
        /// <param name="source">The source reactive list to filter.</param>
        /// <exception cref="ArgumentNullException">Thrown when <c>source</c> is <see langword="null"/>.</exception>
        public State(IReactiveList<T> source)
        {
            ThrowHelper.ThrowIfNull(source);

            ObservableCollection<T> filteredItems = [];
            _buffer = new(source, filteredItems, new(source));
            CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(filteredItems);
            Items = new(filteredItems);
        }

        /// <summary>Gets the observable stream of collection-change notifications.</summary>
        public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

        /// <summary>Gets the observable stream of property-change notifications.</summary>
        public IObservable<PropertyChangedEventArgs> PropertyChanges => _propertyChanges;

        /// <summary>Gets the number of items currently in the filtered view.</summary>
        public int Count => _buffer.FilteredItems.Count;

        /// <summary>Gets the read-only collection exposed by the facade.</summary>
        public ReadOnlyObservableCollection<T> Items { get; }

        /// <summary>Gets the item at the specified index.</summary>
        /// <param name="index">The zero-based index of the item to get.</param>
        /// <returns>The item at the specified index.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetItem(int index) => _buffer.FilteredItems[index];

        /// <summary>Starts dynamic-filter and source subscriptions after this state is fully constructed.</summary>
        /// <param name="filterObservable">An observable that emits filter predicates.</param>
        /// <param name="scheduler">The scheduler for dispatching updates.</param>
        /// <param name="throttle">The throttle duration for updates.</param>
        public void Start(
            IObservable<Func<T, bool>> filterObservable,
            ISequencer scheduler,
            TimeSpan throttle)
        {
            FilteredViewReconciler.RequestRebuild(_buffer, _currentFilter);

            var filters = throttle > TimeSpan.Zero ? filterObservable.Throttle(throttle) : filterObservable;
            var filterSubscription = filters
                .ObserveOn(scheduler)
                .Subscribe(OnFilterChanged);
            _disposables.Add(filterSubscription);

            _disposables.Add(FilteredViewReconciler.SubscribeChanges(_buffer, throttle, scheduler, OnSourceChanged));
        }

        /// <summary>Gets an enumerator over the filtered items.</summary>
        /// <returns>An enumerator over the filtered items.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IEnumerator<T> GetEnumerator() => _buffer.FilteredItems.GetEnumerator();

        /// <summary>Rebuilds the filtered view using its current predicate.</summary>
        public void Refresh()
        {
            lock (_lock)
            {
                FilteredViewReconciler.RefreshFromSource(_buffer, _currentFilter);
            }

            EmitCountChanged();
        }

        /// <summary>Stops the dynamic-filter and source subscriptions.</summary>
        public void Dispose()
        {
            _disposables.Dispose();
            _propertyChanges.Dispose();
        }

        /// <summary>Handles filter change notifications.</summary>
        /// <param name="newFilter">The new filter value.</param>
        private void OnFilterChanged(Func<T, bool> newFilter)
        {
            lock (_lock)
            {
                _currentFilter = newFilter ?? (static _ => true);
                FilteredViewReconciler.RequestRebuild(_buffer, _currentFilter);
            }

            EmitCountChanged();
        }

        /// <summary>Consumes retained source changes without reading ahead of queued notifications.</summary>
        private void OnSourceChanged()
        {
            lock (_lock)
            {
                FilteredViewReconciler.ApplyUpdates(_buffer, _currentFilter);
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
    }
}
