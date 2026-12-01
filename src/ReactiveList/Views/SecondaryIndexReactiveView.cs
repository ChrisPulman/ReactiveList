// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif

/// <summary>
/// Provides a reactive view over a <see cref="QuaternaryDictionary{TKey, TValue}"/> filtered by a secondary index key.
/// The view automatically updates when the source dictionary changes.
/// </summary>
/// <typeparam name="TKey">The type of primary keys in the dictionary.</typeparam>
/// <typeparam name="TValue">The type of values in the dictionary.</typeparam>
[System.Diagnostics.DebuggerDisplay("SecondaryIndexReactiveView: {Count}")]
public sealed class SecondaryIndexReactiveView<TKey, TValue> : IReadOnlyList<TValue>, INotifyCollectionChanged,
    INotifyPropertyChanged, IReactiveView<SecondaryIndexReactiveView<TKey, TValue>, TValue>
where TKey : notnull
{
    /// <summary>The name of the property raised after the view changes.</summary>
    private const string CountPropertyName = "Count";

    /// <summary>The projection that owns the collection and source subscription.</summary>
    private readonly StreamProjection<KeyValuePair<TKey, TValue>, TValue> _projection;

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade, created when a handler is first added.</summary>
    private FacadeRelayState? _relays;

    /// <summary>Initializes a new instance of the <see cref="SecondaryIndexReactiveView{TKey, TValue}"/> class.</summary>
    /// <param name="source">The source dictionary to filter.</param>
    /// <param name="matches">Determines whether a value belongs in the view.</param>
    /// <exception cref="ArgumentNullException">Thrown when <c>source</c> is <see langword="null"/>.</exception>
    private SecondaryIndexReactiveView(QuaternaryDictionary<TKey, TValue> source, Func<TValue, bool> matches)
    {
        ArgumentExceptionHelper.ThrowIfNull(source);

        _projection = new(
            source,
            static entry => entry.Value,
            ViewSourceRules.Create(source, static entry => entry.Value, matches),
            CountPropertyName);
        Items = _projection.Items;
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(ref _relays, this, _projection.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(ref _relays, this, _projection.PropertyChanges, value);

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

    /// <summary>Gets the number of items in the filtered view.</summary>
    public int Count => _projection.Target.Count;

    /// <summary>Gets the underlying read-only observable collection for UI binding.</summary>
    public ReadOnlyObservableCollection<TValue> Items { get; }

    /// <summary>Gets the item at the specified index.</summary>
    /// <param name="index">The zero-based index of the item to get.</param>
    /// <returns>The item at the specified index.</returns>
    public TValue this[int index] => _projection.Target[index];

    /// <summary>Creates a typed instance of <see cref="SecondaryIndexReactiveView{TKey, TValue}"/> for a secondary index key.</summary>
    /// <typeparam name="TIndexKey">The type of the secondary index key.</typeparam>
    /// <param name="source">The source dictionary to filter.</param>
    /// <param name="indexName">The name of the secondary index.</param>
    /// <param name="indexKey">The key value to filter on.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The throttle duration for updates. Zero disables throttling; updates still use the specified scheduler.</param>
    /// <returns>A new <see cref="SecondaryIndexReactiveView{TKey, TValue}"/> bound to the specified index key.</returns>
    public static SecondaryIndexReactiveView<TKey, TValue> Create<TIndexKey>(
        QuaternaryDictionary<TKey, TValue> source,
        string indexName,
        TIndexKey indexKey,
        ISequencer scheduler,
        TimeSpan throttle)
        where TIndexKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(source);
        ArgumentExceptionHelper.ThrowIfNull(indexName);

        var view = new SecondaryIndexReactiveView<TKey, TValue>(
            source,
            value => value is not null && source.ValueMatchesSecondaryIndex(indexName, value, indexKey));
        view._projection.StartFromSource(throttle, scheduler, quietFirstFill: true);
        return view;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<TValue> GetEnumerator() => _projection.Target.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Forces a rebuild of the filtered view from the source.</summary>
    public void Refresh()
    {
        _projection.RequestResync();
        _projection.Drain();
    }

    /// <summary>Assigns the current collection of items to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the current read-only observable collection of items. Cannot be null.</param>
    /// <returns>The current instance of <see cref="SecondaryIndexReactiveView{TKey, TValue}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    /// <remarks>This method is typically used to bind the internal collection to an external property, such
    /// as a view model property, in a reactive UI pattern.</remarks>
    public SecondaryIndexReactiveView<TKey, TValue> ToProperty(Action<ReadOnlyObservableCollection<TValue>> propertySetter)
    {
        ArgumentExceptionHelper.ThrowIfNull(propertySetter);
        propertySetter(Items);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of items contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of items managed by this view.</param>
    /// <returns>The current <see cref="SecondaryIndexReactiveView{TKey, TValue}"/> instance.</returns>
    public SecondaryIndexReactiveView<TKey, TValue> ToProperty(out ReadOnlyObservableCollection<TValue> collection)
    {
        collection = Items;
        return this;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _projection.Dispose();
}
