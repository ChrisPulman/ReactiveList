// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A read-only, observable view of the items a live query includes.</summary>
/// <typeparam name="T">The type of elements in the view.</typeparam>
[System.Diagnostics.DebuggerDisplay("LiveView: {Count}")]
public sealed class LiveView<T> : IReadOnlyList<T>, INotifyCollectionChanged, INotifyPropertyChanged, IReactiveView<LiveView<T>, T>
    where T : notnull
{
    /// <summary>Holds the synchronization gate and lazy notification relays for this facade.</summary>
    private readonly FacadeRelayState _relays = new();

    /// <summary>The engine that owns the items and the source subscription.</summary>
    private readonly ILiveViewCore<T> _core;

    /// <summary>Initializes a new instance of the <see cref="LiveView{T}"/> class.</summary>
    /// <param name="core">The engine that owns the items and the source subscription.</param>
    internal LiveView(ILiveViewCore<T> core) => _core = core;

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => FacadeNotificationHelper.AddCollectionChanged(_relays, this, _core.CollectionChanges, value);

        remove => FacadeNotificationHelper.RemoveCollectionChanged(_relays, value);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => FacadeNotificationHelper.AddPropertyChanged(_relays, this, _core.PropertyChanges, value);

        remove => FacadeNotificationHelper.RemovePropertyChanged(_relays, value);
    }

    /// <summary>Gets or sets the size above which one applied batch raises a single reset instead of one notification per item.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>
    /// The default is <see cref="int.MaxValue"/>, so every changed item raises its own notification.
    /// A larger batch, or a window change that moves more items than the limit, updates the collection first and then raises one reset.
    /// </remarks>
    public int BatchResetLimit
    {
        get => _core.ResetLimit;
        set
        {
            ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(value);
            _core.ResetLimit = value;
        }
    }

    /// <summary>Gets the number of items in the view.</summary>
    public int Count => _core.Storage.ReadCount();

    /// <summary>Gets the read-only observable collection for UI binding.</summary>
    /// <remarks>Access the binding collection on the view's scheduler. Enumerate the view itself for a snapshot from any thread.</remarks>
    public ReadOnlyObservableCollection<T> Items => _core.Items;

    /// <summary>Gets the item at the specified index.</summary>
    /// <param name="index">The zero-based index of the item to get.</param>
    /// <returns>The item at the specified index.</returns>
    public T this[int index] => _core.Storage.ReadAt(index);

    /// <summary>Enumerates a snapshot of the view's items.</summary>
    /// <returns>An enumerator over the captured contents.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_core.Storage.CopySnapshot()).GetEnumerator();

    /// <summary>Forces a rebuild of the view from the source.</summary>
    /// <remarks>Views over sharded collections rebuild from a fresh copy of the source, which runs the query's delegates over every item again.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _core.Refresh();

    /// <summary>Assigns the items collection to a property using the specified setter action.</summary>
    /// <param name="propertySetter">An action that sets a property to the read-only observable collection of items.</param>
    /// <returns>The current instance, to enable method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="propertySetter"/> is null.</exception>
    public LiveView<T> ToProperty(Action<ReadOnlyObservableCollection<T>> propertySetter)
    {
        _ = ReactiveViewHelpers.BindToProperty(this, Items, propertySetter);
        return this;
    }

    /// <summary>Returns the current instance and provides the read-only observable collection of items.</summary>
    /// <param name="collection">When this method returns, contains the read-only observable collection of items.</param>
    /// <returns>The current instance.</returns>
    public LiveView<T> ToProperty(out ReadOnlyObservableCollection<T> collection)
    {
        collection = Items;
        return this;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _core.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
