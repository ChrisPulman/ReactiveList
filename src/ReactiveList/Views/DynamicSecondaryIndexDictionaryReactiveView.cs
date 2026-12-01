// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Views;
#else
namespace ReactiveList.Views;
#endif

/// <summary>
/// Provides a reactive view over a <see cref="QuaternaryDictionary{TKey, TValue}"/> filtered by secondary index keys
/// that can change dynamically. The view rebuilds when the key observable emits new keys.
/// Returns KeyValuePairs to support dictionary iteration patterns.
/// </summary>
/// <typeparam name="TKey">The type of keys in the dictionary.</typeparam>
/// <typeparam name="TValue">The type of values in the dictionary.</typeparam>
[System.Diagnostics.DebuggerDisplay("DynamicSecondaryIndexDictionaryReactiveView: {Count}")]
public sealed class DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue> :
    IReadOnlyList<KeyValuePair<TKey, TValue>>,
    INotifyCollectionChanged,
    INotifyPropertyChanged,
    IReactiveView<DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue>, KeyValuePair<TKey, TValue>>
where TKey : notnull
{
    /// <summary>The name of the property raised after the view changes.</summary>
    private const string CountPropertyName = "Count";

    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The indexed dictionary whose changes feed this view.</summary>
    private readonly QuaternaryDictionary<TKey, TValue> _source;

    /// <summary>The name of the secondary index queried by this view.</summary>
    private readonly string _indexName;

    /// <summary>Validates current membership for a boxed secondary-index key.</summary>
    private readonly Func<QuaternaryDictionary<TKey, TValue>, string, TValue, object, bool> _valueMatchesIndex;

    /// <summary>The projection that owns the collection and source subscription.</summary>
    private readonly StreamProjection<KeyValuePair<TKey, TValue>, KeyValuePair<TKey, TValue>> _projection;

    /// <summary>The subscriptions owned by this view.</summary>
    private readonly MultipleDisposable _disposables = [];

    /// <summary>Initializes a new instance of the <see cref="DynamicSecondaryIndexDictionaryReactiveView{TKey, TValue}"/> class.</summary>
    /// <param name="source">The source dictionary to filter.</param>
    /// <param name="indexName">The name of the secondary index.</param>
    /// <param name="valueMatchesIndex">The delegate used to validate current secondary-index membership.</param>
    /// <exception cref="ArgumentNullException">Thrown when <c>source</c> is <see langword="null"/>.</exception>
    private DynamicSecondaryIndexDictionaryReactiveView(
        QuaternaryDictionary<TKey, TValue> source,
        string indexName,
        Func<QuaternaryDictionary<TKey, TValue>, string, TValue, object, bool> valueMatchesIndex)
    {
        ArgumentExceptionHelper.ThrowIfNull(source);
        ArgumentExceptionHelper.ThrowIfNull(indexName);
        ArgumentExceptionHelper.ThrowIfNull(valueMatchesIndex);

        _source = source;
        _indexName = indexName;
        _valueMatchesIndex = valueMatchesIndex;
        _projection = new(source, static entry => entry, RulesFor([]), CountPropertyName, itemComparer: KeyValueItemComparer<TKey, TValue>.Instance);
        Items = _projection.Items;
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
    public ReadOnlyObservableCollection<KeyValuePair<TKey, TValue>> Items { get; }

    /// <summary>Gets the item at the specified index.</summary>
    /// <param name="index">The zero-based index of the item to get.</param>
    /// <returns>The item at the specified index.</returns>
    public KeyValuePair<TKey, TValue> this[int index] => _projection.Target[index];

    /// <summary>Creates a typed instance of <see cref="DynamicSecondaryIndexDictionaryReactiveView{TKey, TValue}"/> for dynamic secondary index keys.</summary>
    /// <typeparam name="TIndexKey">The type of the secondary index key.</typeparam>
    /// <param name="source">The source dictionary to filter.</param>
    /// <param name="indexName">The name of the secondary index.</param>
    /// <param name="keysObservable">An observable of key arrays to filter by.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The quiet period before reconciling indexed entries; zero dispatches without debounce.</param>
    /// <returns>A <see cref="DynamicSecondaryIndexDictionaryReactiveView{TKey, TValue}"/> instance.</returns>
    public static DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue> Create<TIndexKey>(
        QuaternaryDictionary<TKey, TValue> source,
        string indexName,
        IObservable<TIndexKey[]> keysObservable,
        ISequencer scheduler,
        TimeSpan throttle)
        where TIndexKey : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(keysObservable);
        ArgumentExceptionHelper.ThrowIfNull(scheduler);

        var typedKeys = keysObservable.Select(static keys =>
        {
            var boxedKeys = new object[keys.Length];
            for (var i = 0; i < keys.Length; i++)
            {
                boxedKeys[i] = keys[i];
            }

            return boxedKeys;
        });
        var view = new DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue>(
            source,
            indexName,
            static (dict, name, value, key) => dict.ValueMatchesSecondaryIndex(name, value, (TIndexKey)key));
        view.Start(typedKeys, scheduler, throttle);
        return view;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => _projection.Target.GetEnumerator();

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
    /// <returns>The current instance of <see cref="DynamicSecondaryIndexDictionaryReactiveView{TKey, TValue}"/> to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    /// <remarks>This method is typically used to bind the internal collection to an external property, such
    /// as a view model property, in a reactive UI pattern.</remarks>
    public DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue> ToProperty(Action<ReadOnlyObservableCollection<KeyValuePair<TKey, TValue>>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides a read-only observable collection of items contained in the view.</summary>
    /// <param name="collection">When this method returns, contains a read-only observable collection of items managed by this view.</param>
    /// <returns>The current <see cref="DynamicSecondaryIndexDictionaryReactiveView{TKey, TValue}"/> instance.</returns>
    public DynamicSecondaryIndexDictionaryReactiveView<TKey, TValue> ToProperty(out ReadOnlyObservableCollection<KeyValuePair<TKey, TValue>> collection)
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

    /// <summary>Builds the projection rules for a set of boxed keys.</summary>
    /// <param name="keys">The keys to include.</param>
    /// <returns>The rules.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ProjectionRules<KeyValuePair<TKey, TValue>> RulesFor(object[] keys) =>
        ViewSourceRules.Create(
            _source,
            entry => entry.Value is not null && MatchesAny(entry.Value, keys),
            static (left, right) => EqualityComparer<TKey>.Default.Equals(left.Key, right.Key));

    /// <summary>Determines whether a value matches any of the keys.</summary>
    /// <param name="value">The value to test.</param>
    /// <param name="keys">The boxed keys.</param>
    /// <returns><see langword="true"/> when the value matches one of the keys.</returns>
    private bool MatchesAny(TValue value, object[] keys)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            if (_valueMatchesIndex(_source, _indexName, value, keys[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Applies the first key set, starts observing the source and follows later key changes.</summary>
    /// <param name="keysObservable">An observable of key arrays to filter by.</param>
    /// <param name="scheduler">The scheduler for dispatching updates.</param>
    /// <param name="throttle">The throttle duration for updates.</param>
    private void Start(IObservable<object[]> keysObservable, ISequencer scheduler, TimeSpan throttle)
    {
        var initial = ReactiveViewHelpers.ProbeInitialValue(keysObservable);
        if (initial.HasValue)
        {
            _projection.SetRules(RulesFor(initial.Value ?? []));
        }

        _projection.StartFromSource(throttle, scheduler, quietFirstFill: true);

        var keyChanges = initial.HasValue ? keysObservable.Skip(1) : keysObservable;
        _ = keyChanges
            .Subscribe(OnKeysChanged)
            .DisposeWith(_disposables);
    }

    /// <summary>Applies a new set of keys and rebuilds the view.</summary>
    /// <param name="keys">The keys now included in the view.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnKeysChanged(object[]? keys) => _projection.SetRules(RulesFor(keys ?? []));
}
