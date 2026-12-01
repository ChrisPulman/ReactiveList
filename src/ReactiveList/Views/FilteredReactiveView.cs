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
    /// <summary>The engine that owns filtering and the source subscription.</summary>
    private readonly FilteredViewEngine<T> _engine;

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade, created when a handler is first added.</summary>
    private FacadeRelayState? _relays;

    /// <summary>Initializes a new instance of the <see cref="FilteredReactiveView{T}"/> class.</summary>
    /// <param name="source">The source reactive list to filter.</param>
    /// <param name="filter">The filter predicate.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The coalescing window before retained source changes are applied; zero applies them immediately.</param>
    public FilteredReactiveView(
        IReactiveList<T> source,
        Func<T, bool> filter,
        ISequencer scheduler,
        TimeSpan throttle)
    {
        ArgumentExceptionHelper.ThrowIfNull(scheduler);
        _engine = new(source, filter);
        _engine.Start(throttle, scheduler);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(ref _relays, this, _engine.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(ref _relays, this, _engine.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets or sets the size above which one applied batch raises a single reset instead of one notification per item.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>The default is <see cref="int.MaxValue"/>, so every changed item raises its own notification. A larger batch updates the collection first and then raises one reset.</remarks>
    public int BatchResetLimit
    {
        get => _engine.Filtered.ResetLimit;
        set
        {
            ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(value);
            _engine.Filtered.ResetLimit = value;
        }
    }

    /// <summary>Gets the number of items in the filtered view.</summary>
    public int Count => _engine.Filtered.Count;

    /// <summary>Gets the underlying read-only observable collection for UI binding.</summary>
    public ReadOnlyObservableCollection<T> Items => _engine.Items;

    /// <summary>Gets the item at the specified index.</summary>
    /// <param name="index">The zero-based index of the item to get.</param>
    /// <returns>The item at the specified index.</returns>
    public T this[int index] => _engine.Filtered[index];

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _engine.Filtered.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Forces a rebuild of the filtered view from the source.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _engine.Refresh();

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
    public void Dispose() => _engine.Dispose();
}
