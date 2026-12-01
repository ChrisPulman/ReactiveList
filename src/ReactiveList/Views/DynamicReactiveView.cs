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
/// observable data stream and supports dynamically changing filter predicates.
/// </summary>
/// <typeparam name="T">The type of items contained in the view. Must be non-nullable.</typeparam>
/// <remarks>DynamicReactiveView of T maintains a live, read-only collection that reflects both an initial snapshot
/// and ongoing changes from an observable source. The view automatically rebuilds when the filter predicate changes,
/// and applies the current filter to all incoming items. Updates are batched to optimize UI responsiveness. This class
/// is designed for scenarios where a UI or other consumer needs to observe a collection that changes over time with
/// dynamic filtering, such as search functionality in MVVM applications. The view raises property change notifications
/// when its contents are updated. Thread safety is provided for UI-bound scenarios by observing updates on the
/// specified scheduler.</remarks>
[System.Diagnostics.DebuggerDisplay("DynamicReactiveView: {Items}")]
public class DynamicReactiveView<T> : INotifyPropertyChanged, IReactiveView<DynamicReactiveView<T>, T>
where T : notnull
{
    /// <summary>The name of the property raised after the view changes.</summary>
    private const string ItemsPropertyName = "Items";

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The source whose notifications update this view.</summary>
    private readonly IReactiveSource<T> _source;

    /// <summary>The projection that owns the collection and source subscription.</summary>
    private readonly StreamProjection<T, T> _projection;

    /// <summary>The subscriptions owned by this view.</summary>
    private readonly MultipleDisposable _disposables = [];

    /// <summary>Indicates whether this view has been disposed.</summary>
    private int _disposedValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="DynamicReactiveView{T}"/> class, providing a filtered, observable,
    /// and throttled view over a quaternary source that can respond to dynamically changing filter predicates.
    /// </summary>
    /// <param name="source">The quaternary source to observe for changes. Cannot be null.</param>
    /// <param name="filterObservable">An observable sequence of filter predicates. When a new predicate is emitted, the view rebuilds its contents.</param>
    /// <param name="throttle">The time interval used to batch incoming notifications from the stream before processing.</param>
    /// <param name="scheduler">The scheduler on which to observe and process batched notifications, typically used to marshal updates to the
    /// appropriate thread (such as the UI thread).</param>
    /// <exception cref="ArgumentNullException">Thrown if source, filterObservable, or scheduler is null.</exception>
    /// <remarks>The view is populated with items from the source that satisfy the initial filter (all items
    /// by default), and then kept up to date by subscribing to the source's change stream. When the filter observable
    /// emits a new predicate, the view completely rebuilds its contents. Notifications are buffered according to the
    /// specified throttle interval and processed on the given scheduler.</remarks>
#if NET8_0_OR_GREATER
    public DynamicReactiveView(IReactiveSource<T> source, IObservable<Func<T, bool>> filterObservable, in TimeSpan throttle, ISequencer scheduler)
#else
    public DynamicReactiveView(IReactiveSource<T> source, IObservable<Func<T, bool>> filterObservable, TimeSpan throttle, ISequencer scheduler)
#endif
    {
        ArgumentExceptionHelper.ThrowIfNull(source);
        ArgumentExceptionHelper.ThrowIfNull(filterObservable);
        ArgumentExceptionHelper.ThrowIfNull(scheduler);

        _source = source;
        var initial = ReactiveViewHelpers.ProbeInitialValue(filterObservable);
        _projection = new(source, static item => item, RulesFor(source, initial.Value), ItemsPropertyName);
        Items = _projection.Items;
        _projection.StartFromSource(source.Stream, throttle, scheduler);

        var filterChanges = initial.HasValue ? filterObservable.Skip(1) : filterObservable;
        _ = filterChanges
            .ObserveOn(scheduler)
            .Subscribe(OnFilterChanged)
            .DisposeWith(_disposables);
    }

    /// <summary>Occurs when a property value changes.</summary>
    /// <remarks>This event is typically raised by classes that implement the <see
    /// cref="INotifyPropertyChanged"/> interface to notify clients, such as data-binding frameworks, that a property
    /// value has changed.</remarks>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _projection.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets a read-only, observable collection of items of type T.</summary>
    /// <remarks>The collection reflects changes to the underlying data source and notifies observers of any
    /// modifications. Items cannot be added to or removed from this collection directly.</remarks>
    public ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Assigns the current collection of items to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the current read-only observable collection of items. Cannot be null.</param>
    /// <returns>The current instance of <see cref="DynamicReactiveView{T}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    /// <remarks>This method is typically used to bind the internal collection to an external property, such
    /// as a view model property, in a reactive UI pattern.</remarks>
    public DynamicReactiveView<T> ToProperty(Action<ReadOnlyObservableCollection<T>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of items contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of items of type <typeparamref name="T"/>
    /// managed by the view.</param>
    /// <returns>The current <see cref="DynamicReactiveView{T}"/> instance.</returns>
    public DynamicReactiveView<T> ToProperty(out ReadOnlyObservableCollection<T> collection)
    {
        collection = Items;
        return this;
    }

    /// <summary>Releases all resources used by the current instance of the class.</summary>
    /// <remarks>Call this method when you are finished using the object to release unmanaged resources and
    /// perform other cleanup operations. After calling Dispose, the object should not be used further.</remarks>
    public void Dispose()
    {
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

        if (!disposing)
        {
            return;
        }

        _disposables.Dispose();
        _projection.Dispose();
    }

    /// <summary>Builds the projection rules for a filter.</summary>
    /// <param name="source">The source to filter.</param>
    /// <param name="filter">The filter, or <see langword="null"/> to include everything.</param>
    /// <returns>The rules.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ProjectionRules<T> RulesFor(IReactiveSource<T> source, Func<T, bool>? filter) =>
        ViewSourceRules.Create(source, filter ?? (static _ => true));

    /// <summary>Applies a new filter and rebuilds the view.</summary>
    /// <param name="filter">The new filter, or <see langword="null"/> to include everything.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnFilterChanged(Func<T, bool>? filter) => _projection.SetRules(RulesFor(_source, filter));
}
