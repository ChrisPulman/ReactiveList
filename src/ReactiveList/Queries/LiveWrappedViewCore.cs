// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Presents an existing view class as the engine behind a <see cref="LiveView{T}"/>.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveWrappedViewCore<T> : ILiveViewCore<T>
    where T : notnull
{
    /// <summary>Rebuilds the view, or <see langword="null"/> when the view always stays exact.</summary>
    private readonly Action? _refresh;

    /// <summary>The wrapped view.</summary>
    private readonly IDisposable _view;

    /// <summary>Initializes a new instance of the <see cref="LiveWrappedViewCore{T}"/> class.</summary>
    /// <param name="items">The wrapped view's items.</param>
    /// <param name="storage">The wrapped view's synchronized storage.</param>
    /// <param name="collection">The wrapped view as a collection-change source.</param>
    /// <param name="properties">The wrapped view as a property-change source.</param>
    /// <param name="refresh">Rebuilds the view, or <see langword="null"/> when the view always stays exact.</param>
    /// <param name="view">The wrapped view.</param>
    internal LiveWrappedViewCore(
        ReadOnlyObservableCollection<T> items,
        BatchObservableCollection<T> storage,
        INotifyCollectionChanged collection,
        INotifyPropertyChanged properties,
        Action? refresh,
        IDisposable view)
    {
        Items = items;
        Storage = storage;
        _refresh = refresh;
        _view = view;
        CollectionChanges = LiveEventObservables.Collection(collection);
        PropertyChanges = LiveEventObservables.Property(properties);
    }

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<T> Items { get; }

    /// <inheritdoc/>
    public BatchObservableCollection<T> Storage { get; }

    /// <inheritdoc/>
    public int ResetLimit
    {
        get => Storage.ResetLimit;
        set => Storage.ResetLimit = value;
    }

    /// <inheritdoc/>
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges { get; }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _view.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _refresh?.Invoke();
}
