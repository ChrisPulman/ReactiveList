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
    /// <summary>The name of the property raised after the view changes.</summary>
    private const string CountPropertyName = "Count";

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The indexed list whose changes feed this view.</summary>
    private readonly QuaternaryList<T> _source;

    /// <summary>The name of the secondary index queried by this view.</summary>
    private readonly string _indexName;

    /// <summary>The projection that owns the collection and source subscription.</summary>
    private readonly StreamProjection<T, T> _projection;

    /// <summary>The subscriptions owned by this view.</summary>
    private readonly MultipleDisposable _disposables = [];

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
        ArgumentExceptionHelper.ThrowIfNull(source);
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        ArgumentExceptionHelper.ThrowIfNull(keysObservable);
        ArgumentExceptionHelper.ThrowIfNull(scheduler);

        _source = source;
        _indexName = indexName;
        var initial = ReactiveViewHelpers.ProbeInitialValue(keysObservable);
        _projection = new(source, static item => item, RulesFor(initial.Value), CountPropertyName);
        Items = _projection.Items;
        _projection.StartFromSource(throttle, scheduler, quietFirstFill: true);

        var keyChanges = initial.HasValue ? keysObservable.Skip(1) : keysObservable;
        _ = keyChanges
            .Subscribe(OnKeysChanged)
            .DisposeWith(_disposables);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(_relays, this, _projection.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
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

    /// <summary>Gets the number of items in the filtered view.</summary>
    public int Count => _projection.Target.Count;

    /// <summary>Gets the underlying read-only observable collection for UI binding.</summary>
    public ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the item at the specified index.</summary>
    /// <param name="index">The zero-based index of the item to get.</param>
    /// <returns>The item at the specified index.</returns>
    public T this[int index] => _projection.Target[index];

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _projection.Target.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Forces a rebuild of the filtered view from the source.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _projection.Refresh();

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
    public void Dispose()
    {
        _disposables.Dispose();
        _projection.Dispose();
    }

    /// <summary>Builds the projection rules for a set of keys.</summary>
    /// <param name="keys">The keys to include, or <see langword="null"/> for none.</param>
    /// <returns>The rules.</returns>
    private ProjectionRules<T> RulesFor(TKey[]? keys)
    {
        var current = keys is null ? [] : new List<TKey>(keys);
        return ViewSourceRules.Create(_source, item => MatchesAny(current, item));
    }

    /// <summary>Determines whether an item matches any of the keys.</summary>
    /// <param name="keys">The keys.</param>
    /// <param name="item">The item to test.</param>
    /// <returns><see langword="true"/> when the item matches one of the keys.</returns>
    private bool MatchesAny(List<TKey> keys, T item)
    {
        for (var i = 0; i < keys.Count; i++)
        {
            if (_source.ItemMatchesSecondaryIndex(_indexName, item, keys[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Applies a new set of keys and rebuilds the view.</summary>
    /// <param name="keys">The keys now included in the view.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnKeysChanged(TKey[] keys) => _projection.SetRules(RulesFor(keys));
}
