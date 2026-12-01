// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif

/// <summary>
/// Represents a filtered, observable view over a collection that updates in response to changes from an
/// observable data stream.
/// </summary>
/// <typeparam name="T">The type of items contained in the view. Must be non-nullable.</typeparam>
/// <remarks>The view holds an initial snapshot plus ongoing changes from the source stream, applies a filter to every
/// item and batches updates. It raises property change notifications when its contents are updated. Item order follows
/// arrival order rather than source order.</remarks>
[System.Diagnostics.DebuggerDisplay("ReactiveView: {Items}")]
public sealed class ReactiveView<T> : INotifyPropertyChanged, IReactiveView<ReactiveView<T>, T>
where T : notnull
{
    /// <summary>The name of the property raised after the view changes.</summary>
    private const string ItemsPropertyName = "Items";

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The projection that owns the collection and source subscription.</summary>
    private readonly StreamProjection<T, T> _projection;

    /// <summary>Indicates whether this view has been disposed.</summary>
    private int _disposedValue;

    /// <summary>Initializes a new instance of the <see cref="ReactiveView{T}"/> class from a notification stream and an initial snapshot.</summary>
    /// <param name="stream">An observable sequence of cache notifications to monitor for changes. Cannot be null.</param>
    /// <param name="snapshot">An optional initial collection of items to populate the view before processing the stream. Only items matching
    /// the filter are included.</param>
    /// <param name="filter">A predicate used to determine which items from the snapshot and stream are included in the view. Cannot be null.</param>
    /// <param name="throttle">The time interval used to batch incoming notifications from the stream before processing.</param>
    /// <param name="scheduler">The scheduler on which to observe and process batched notifications, typically used to marshal updates to the
    /// appropriate thread (such as the UI thread).</param>
    /// <exception cref="ArgumentNullException">Thrown if stream or filter is null.</exception>
    /// <remarks>Changes that land between taking the snapshot and subscribing are not seen, because a bare stream cannot
    /// be rebuilt. Use a constructor that takes the source when that matters.</remarks>
#if NET8_0_OR_GREATER
    public ReactiveView(IObservable<CacheNotify<T>> stream, IEnumerable<T> snapshot, Func<T, bool> filter, in TimeSpan throttle, ISequencer scheduler)
#else
    public ReactiveView(IObservable<CacheNotify<T>> stream, IEnumerable<T> snapshot, Func<T, bool> filter, TimeSpan throttle, ISequencer scheduler)
#endif
    {
        ArgumentExceptionHelper.ThrowIfNull(stream);
        ArgumentExceptionHelper.ThrowIfNull(filter);

        _projection = new(null, static item => item, new(filter, null, null), ItemsPropertyName);
        Items = _projection.Items;
        _projection.StartFromSnapshot(stream, snapshot, throttle, scheduler);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReactiveView{T}"/> class that observes <paramref name="source"/> and
    /// rebuilds itself from it whenever a notification cannot be applied exactly.
    /// </summary>
    /// <param name="source">The source to project.</param>
    /// <param name="filter">A predicate used to determine which source items are included in the view.</param>
    /// <param name="throttle">The coalescing window for incoming notifications.</param>
    /// <param name="scheduler">The scheduler on which notifications are applied.</param>
    /// <param name="sameEntry">Tells whether two items are the same source entry, for keyed sources whose updates do not name the replaced item.</param>
    /// <param name="synchronizeReads">Whether the facade reads the collection independently of the dispatcher.</param>
#if NET8_0_OR_GREATER
    internal ReactiveView(IReactiveSource<T> source, Func<T, bool> filter, in TimeSpan throttle, ISequencer scheduler, Func<T, T, bool>? sameEntry = null, bool synchronizeReads = false)
#else
    internal ReactiveView(IReactiveSource<T> source, Func<T, bool> filter, TimeSpan throttle, ISequencer scheduler, Func<T, T, bool>? sameEntry = null, bool synchronizeReads = false)
#endif
    {
        ArgumentExceptionHelper.ThrowIfNull(source);
        ArgumentExceptionHelper.ThrowIfNull(filter);

        _projection = new(source, static item => item, ViewSourceRules.Create(source, filter, sameEntry), ItemsPropertyName, synchronizeReads);
        Items = _projection.Items;
        _projection.StartFromSource(source.Stream, throttle, scheduler);
    }

    /// <summary>Occurs when a property value changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _projection.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets or sets the size above which one applied batch raises a single reset instead of one notification per item.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>The default is <see cref="int.MaxValue"/>, so every changed item raises its own notification. A larger batch updates the collection first and then raises one reset.</remarks>
    public int BatchResetLimit
    {
        get => _projection.Target.ResetLimit;
        set
        {
            ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(value);
            _projection.Target.ResetLimit = value;
        }
    }

    /// <summary>Gets a read-only, observable collection of items of type T.</summary>
    /// <remarks>The collection reflects changes to the underlying data source and notifies observers of any
    /// modifications. Items cannot be added to or removed from this collection directly.</remarks>
    public ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the underlying storage for the live-query facade.</summary>
    internal BatchObservableCollection<T> Storage => _projection.Target;

    /// <summary>Gets how many times the view rebuilt itself from its source instead of applying a notification.</summary>
    internal int ResyncCount => _projection.ResyncCount;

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
    public ReactiveView<T> ToProperty(out ReadOnlyObservableCollection<T> collection)
    {
        collection = Items;
        return this;
    }

    /// <summary>Releases all resources used by the current instance of the class.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedValue, 1) != 0)
        {
            return;
        }

        _projection.Dispose();
    }
}
