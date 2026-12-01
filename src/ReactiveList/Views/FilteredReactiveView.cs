// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif
/// <summary>Provides a filtered, read-only view over an <see cref="IReactiveList{T}"/> that updates when the source changes.</summary>
/// <typeparam name="T">The type of elements in the view.</typeparam>
[System.Diagnostics.DebuggerDisplay("FilteredReactiveView: {Count}")]
public sealed class FilteredReactiveView<T> : IReadOnlyList<T>, INotifyCollectionChanged, INotifyPropertyChanged, IReactiveView<FilteredReactiveView<T>, T>
where T : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The completed state object that owns filtering and source subscriptions.</summary>
    private readonly State _state;

    /// <summary>Initializes a new instance of the <see cref="FilteredReactiveView{T}"/> class.</summary>
    /// <param name="source">The source reactive list to filter.</param>
    /// <param name="filter">The filter predicate.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The quiet period before consuming retained source changes; zero dispatches without debounce.</param>
    public FilteredReactiveView(
        IReactiveList<T> source,
        Func<T, bool> filter,
        ISequencer scheduler,
        TimeSpan throttle)
    {
        _state = new(source, filter, scheduler, throttle);
        _state.Start();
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
    /// <returns>The current instance of <see cref="FilteredReactiveView{T}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    public FilteredReactiveView<T> ToProperty(Action<ReadOnlyObservableCollection<T>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of items contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of items managed by this view.</param>
    /// <returns>The current <see cref="FilteredReactiveView{T}"/> instance.</returns>
    public FilteredReactiveView<T> ToProperty(out ReadOnlyObservableCollection<T> collection)
    {
        collection = Items;
        return this;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _state.Dispose();

    /// <summary>Owns the mutable filtered view after construction has completed.</summary>
    private sealed class State : IDisposable
    {
        /// <summary>The predicate that determines whether an item is included.</summary>
        private readonly Func<T, bool> _filter;

        /// <summary>The scheduler used to dispatch source notifications.</summary>
        private readonly ISequencer _scheduler;

        /// <summary>The throttle applied to source notifications.</summary>
        private readonly TimeSpan _throttle;

        /// <summary>The subscriptions owned by this state.</summary>
        private readonly MultipleDisposable _disposables = [];

        /// <summary>Synchronizes access to the filtered items collection.</summary>
        private readonly Lock _lock = new();

        /// <summary>The buffered reconciliation state shared with <see cref="FilteredViewReconciler"/>.</summary>
        private readonly FilteredViewBufferState<T> _buffer;

        /// <summary>Publishes property-change notifications when subscribed.</summary>
        private readonly Signal<PropertyChangedEventArgs> _propertyChanges = new();

        /// <summary>Initializes a new instance of the <see cref="State"/> class without publishing callbacks.</summary>
        /// <param name="source">The source reactive list to filter.</param>
        /// <param name="filter">The filter predicate.</param>
        /// <param name="scheduler">The scheduler for dispatching updates.</param>
        /// <param name="throttle">The throttle duration for updates.</param>
        /// <exception cref="ArgumentNullException">Thrown when <c>source</c> or <c>filter</c> is <see langword="null"/>.</exception>
        internal State(
            IReactiveList<T> source,
            Func<T, bool> filter,
            ISequencer scheduler,
            TimeSpan throttle)
        {
            ThrowHelper.ThrowIfNull(source);
            ThrowHelper.ThrowIfNull(filter);

            _filter = filter;
            _scheduler = scheduler;
            _throttle = throttle;

            ObservableCollection<T> filteredItems = [];
            _buffer = new(source, filteredItems, new(source));
            CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(filteredItems);
            Items = new(filteredItems);
            FilteredViewReconciler.RequestRebuild(_buffer, _filter);
        }

        /// <summary>Gets the observable stream of collection-change notifications.</summary>
        internal IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

        /// <summary>Gets the observable stream of property-change notifications.</summary>
        internal IObservable<PropertyChangedEventArgs> PropertyChanges => _propertyChanges;

        /// <summary>Gets the number of filtered items.</summary>
        internal int Count => _buffer.FilteredItems.Count;

        /// <summary>Gets the read-only observable filtered items.</summary>
        internal ReadOnlyObservableCollection<T> Items { get; }

        /// <summary>Disposes the source subscription and property signal.</summary>
        public void Dispose()
        {
            _disposables.Dispose();
            _propertyChanges.Dispose();
        }

        /// <summary>Gets the item at the specified index.</summary>
        /// <param name="index">The zero-based item index.</param>
        /// <returns>The filtered item.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal T GetItem(int index) => _buffer.FilteredItems[index];

        /// <summary>Starts source observation after state construction.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Start() =>
            _disposables.Add(FilteredViewReconciler.SubscribeChanges(_buffer, _throttle, _scheduler, OnSourceChanged));

        /// <summary>Returns an enumerator over the filtered items.</summary>
        /// <returns>An enumerator over the filtered items.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal IEnumerator<T> GetEnumerator() => _buffer.FilteredItems.GetEnumerator();

        /// <summary>Rebuilds the view from the current source state.</summary>
        internal void Refresh()
        {
            lock (_lock)
            {
                FilteredViewReconciler.RefreshFromSource(_buffer, _filter);
            }
        }

        /// <summary>Handles source change notifications.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void OnSourceChanged()
        {
            lock (_lock)
            {
                FilteredViewReconciler.ApplyUpdates(_buffer, _filter);
            }

            if (_propertyChanges.HasObservers)
            {
                _propertyChanges.OnNext(new(nameof(Count)));
            }
        }
    }
}
