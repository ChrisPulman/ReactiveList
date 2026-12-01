// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif
/// <summary>
/// Represents a dynamic, filtered, and observable view over a collection that updates in response to changes from an
/// observable data stream.
/// </summary>
/// <typeparam name="T">The type of items contained in the view. Must be non-nullable.</typeparam>
/// <remarks>ReactiveView of T maintains a live, read-only collection that reflects both an initial snapshot and
/// ongoing changes from an observable source. The view automatically applies a filter to all items and batches updates
/// to optimize UI responsiveness. This class is designed for scenarios where a UI or other consumer needs to observe a
/// collection that changes over time, such as in MVVM applications. The view raises property change notifications when
/// its contents are updated. Thread safety is provided for UI-bound scenarios by observing updates on the current
/// synchronization context.</remarks>
[System.Diagnostics.DebuggerDisplay("ReactiveView: {Items}")]
public class ReactiveView<T> : INotifyPropertyChanged, IReactiveView<ReactiveView<T>, T>
where T : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The composed state that owns the collection and source subscription.</summary>
    private readonly State _state;

    /// <summary>Indicates whether this view has been disposed.</summary>
    private int _disposedValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReactiveView{T}"/> class, providing a filtered, observable, and throttled view over.
    /// a stream of cache notifications and an optional initial snapshot.
    /// </summary>
    /// <param name="stream">An observable sequence of cache notifications to monitor for changes. Cannot be null.</param>
    /// <param name="snapshot">An optional initial collection of items to populate the view before processing the stream. Only items matching
    /// the filter are included.</param>
    /// <param name="filter">A predicate used to determine which items from the snapshot and stream are included in the view. Cannot be null.</param>
    /// <param name="throttle">The time interval used to batch incoming notifications from the stream before processing.</param>
    /// <param name="sheduler">The scheduler on which to observe and process batched notifications, typically used to marshal updates to the
    /// appropriate thread (such as the UI thread).</param>
    /// <exception cref="ArgumentNullException">Thrown if stream or filter is null.</exception>
    /// <remarks>The view is populated with items from the initial snapshot that satisfy the filter, and then
    /// kept up to date by subscribing to the provided stream. Notifications from the stream are buffered according to
    /// the specified throttle interval and processed on the given scheduler. This design helps reduce UI update
    /// frequency and ensures thread-safe updates when used with UI frameworks.</remarks>
#if NET8_0_OR_GREATER
    public ReactiveView(IObservable<CacheNotify<T>> stream, IEnumerable<T> snapshot, Func<T, bool> filter, in TimeSpan throttle, ISequencer sheduler)
#else
    public ReactiveView(IObservable<CacheNotify<T>> stream, IEnumerable<T> snapshot, Func<T, bool> filter, TimeSpan throttle, ISequencer sheduler)
#endif
    {
        ThrowHelper.ThrowIfNull(stream);
        ThrowHelper.ThrowIfNull(filter);

        _state = new(snapshot, filter);
        Items = _state.Items;
        _state.Activate(stream, throttle, sheduler);
    }

    /// <summary>Occurs when a property value changes.</summary>
    /// <remarks>This event is typically raised by classes that implement the <see
    /// cref="INotifyPropertyChanged"/> interface to notify clients, such as data-binding frameworks, that a property
    /// value has changed.</remarks>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _state.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets a read-only, observable collection of items of type T.</summary>
    /// <remarks>The collection reflects changes to the underlying data source and notifies observers of any
    /// modifications. Items cannot be added to or removed from this collection directly.</remarks>
    public ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Assigns the current collection of items to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the current read-only observable collection of items. Cannot be null.</param>
    /// <returns>The current instance of <see cref="ReactiveView{T}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    public ReactiveView<T> ToProperty(Action<ReadOnlyObservableCollection<T>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and assigns the underlying items collection to the specified output parameter.</summary>
    /// <param name="collection">When the method returns, contains a read-only observable collection of items managed by this view.</param>
    /// <returns>The current instance of <see cref="ReactiveView{T}"/>.</returns>
    /// <remarks>This method provides direct access to the underlying items collection without modifying the
    /// state of the view. The returned collection reflects the current contents and updates automatically as the view
    /// changes.</remarks>
    public ReactiveView<T> ToProperty(out ReadOnlyObservableCollection<T> collection)
    {
        collection = Items;
        return this;
    }

    /// <summary>Releases all resources used by the current instance of the class.</summary>
    /// <remarks>Call this method when you are finished using the object to release unmanaged resources and
    /// perform other cleanup operations. After calling Dispose, the object should not be used further.</remarks>
    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the unmanaged resources used by the object and optionally releases the managed resources.</summary>
    /// <param name="disposing">true to release both managed and unmanaged resources; false to release only unmanaged resources.</param>
    /// <remarks>This method is called by public Dispose methods and the finalizer. When disposing is true,
    /// this method releases all resources held by managed objects. When disposing is false, only unmanaged resources
    /// are released. Override this method to release resources specific to the derived class.</remarks>
    protected virtual void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref _disposedValue, 1) != 0)
        {
            return;
        }

        if (disposing)
        {
            _state.Dispose();
        }
    }

    /// <summary>Owns the mutable data and active subscription used by the facade.</summary>
    private sealed class State : IDisposable
    {
        /// <summary>The predicate applied to snapshot items and source notifications.</summary>
        private readonly Func<T, bool> _filter;

        /// <summary>The mutable collection backing the public read-only view.</summary>
        private readonly ObservableCollection<T> _target = [];

        /// <summary>Publishes property-change notifications when subscribed.</summary>
        private readonly Signal<PropertyChangedEventArgs> _propertyChanges = new();

        /// <summary>The subscription that feeds source notifications into this state.</summary>
        private IDisposable? _subscription;

        /// <summary>Initializes a new instance of the <see cref="State"/> class from a snapshot.</summary>
        /// <param name="snapshot">The initial items to filter into the view.</param>
        /// <param name="filter">The predicate that controls view membership.</param>
        internal State(IEnumerable<T> snapshot, Func<T, bool> filter)
        {
            _filter = filter;
            Items = new(_target);

            if (snapshot is null)
            {
                return;
            }

            foreach (var item in snapshot)
            {
                if (filter(item))
                {
                    _target.Add(item);
                }
            }
        }

        /// <summary>Gets the observable stream of property-change notifications.</summary>
        internal IObservable<PropertyChangedEventArgs> PropertyChanges => _propertyChanges;

        /// <summary>Gets the read-only collection exposed by the facade.</summary>
        internal ReadOnlyObservableCollection<T> Items { get; }

        /// <summary>Disposes the active source subscription and property signal.</summary>
        public void Dispose()
        {
            _subscription?.Dispose();
            _propertyChanges.Dispose();
        }

        /// <summary>Subscribes this fully initialized state to the source stream.</summary>
        /// <param name="stream">The source notification stream.</param>
        /// <param name="throttle">The interval over which notifications are buffered.</param>
        /// <param name="scheduler">The scheduler on which buffered notifications are observed.</param>
#if NET8_0_OR_GREATER
        internal void Activate(IObservable<CacheNotify<T>> stream, in TimeSpan throttle, ISequencer scheduler) =>
#else
        internal void Activate(IObservable<CacheNotify<T>> stream, TimeSpan throttle, ISequencer scheduler) =>
#endif
            _subscription = stream
                .Buffer(throttle)
                .Keep(static batch => batch.Count > 0)
                .ObserveOn(scheduler)
                .Subscribe(HandleBatch);

        /// <summary>Processes a buffered source batch and returns any pooled payloads.</summary>
        /// <param name="batch">The buffered notifications to process.</param>
        private void HandleBatch(IList<CacheNotify<T>> batch)
        {
            foreach (var notification in batch)
            {
                ApplyChange(notification);
                notification.Batch?.Dispose();
            }

            if (_propertyChanges.HasObservers)
            {
                _propertyChanges.OnNext(new(nameof(Items)));
            }
        }

        /// <summary>Applies one cache notification to the target collection.</summary>
        /// <param name="notification">The notification describing the change to apply.</param>
        private void ApplyChange(CacheNotify<T> notification)
        {
            if (notification.Action is CacheAction.Added)
            {
                ReactiveViewHelpers.AddMatchingItem(_target, notification.Item, _filter);
            }
            else if (notification.Action is CacheAction.Removed)
            {
                if (notification.Item is not null)
                {
                    _ = _target.Remove(notification.Item);
                }
            }
            else if (notification.Action is CacheAction.Updated)
            {
                UpdateItem(notification);
            }
            else if (notification.Action is CacheAction.Refreshed)
            {
                RefreshItem(notification.Item);
            }
            else if (notification.Action is CacheAction.Cleared)
            {
                _target.Clear();
            }
            else if (notification.Action is CacheAction.BatchOperation or CacheAction.BatchAdded)
            {
                ReactiveViewHelpers.AddMatchingBatch(_target, notification.Batch, _filter);
            }
            else if (notification.Action is CacheAction.BatchRemoved)
            {
                ReactiveViewHelpers.RemoveBatch(_target, notification.Batch);
            }
        }

        /// <summary>Updates an item and its membership in the filtered view.</summary>
        /// <param name="notification">The update notification.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void UpdateItem(CacheNotify<T> notification)
        {
            var previous = notification.Previous;
            var current = notification.Item;
            var existingIndex = -1;
            if (previous is not null)
            {
                existingIndex = _target.IndexOf(previous);
            }
            else if (current is not null)
            {
                existingIndex = _target.IndexOf(current);
            }

            if (current is null || !_filter(current))
            {
                if (existingIndex >= 0)
                {
                    _target.RemoveAt(existingIndex);
                }

                return;
            }

            if (existingIndex < 0)
            {
                // Without a previous value there is no reliable way to identify and remove the item being replaced.
                // Preserve the current view rather than appending a potentially duplicate or stale replacement.
                if (previous is not null)
                {
                    _target.Add(current);
                }

                return;
            }

            _target[existingIndex] = current;
        }

        /// <summary>Re-evaluates one item against the view filter.</summary>
        /// <param name="item">The refreshed item.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RefreshItem(T? item)
        {
            if (item is null)
            {
                return;
            }

            var existingIndex = _target.IndexOf(item);
            var shouldInclude = _filter(item);
            if (existingIndex < 0)
            {
                if (!shouldInclude)
                {
                    return;
                }

                _target.Add(item);
                return;
            }

            if (shouldInclude)
            {
                return;
            }

            _target.RemoveAt(existingIndex);
        }
    }
}
