// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Projects the ordered, windowed output of a fused query into the items a view exposes. The order and the window are decided on the items
/// before the projection, so a projection that follows an ordering or a window runs on what the query produced, once per item that enters.
/// </summary>
/// <typeparam name="T">The item type the fused query produces.</typeparam>
/// <typeparam name="TOut">The item type the view exposes.</typeparam>
internal sealed class LiveProjectedViewCore<T, TOut> : ILiveViewCore<TOut>
    where T : notnull
    where TOut : notnull
{
    /// <summary>The fused query that orders and windows the items.</summary>
    private readonly ILiveViewCore<T> _inner;

    /// <summary>Projects an item of the fused query.</summary>
    private readonly Func<T, TOut> _project;

    /// <summary>Lets one thread at a time change the projected items.</summary>
    private readonly LiveChangeSerializer _serializer;

    /// <summary>The projected items.</summary>
    private readonly BatchObservableCollection<TOut> _target = new(synchronizeReads: true);

    /// <summary>Reusable buffer for the projected items of a rebuild.</summary>
    private readonly List<TOut> _rebuilt = [];

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="LiveProjectedViewCore{T, TOut}"/> class.</summary>
    /// <param name="inner">The fused query that orders and windows the items.</param>
    /// <param name="project">Projects an item of the fused query.</param>
    internal LiveProjectedViewCore(ILiveViewCore<T> inner, Func<T, TOut> project)
    {
        _inner = inner;
        _project = project;
        Items = new(_target);
        CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(_target);
        PropertyChanges = FacadeNotificationHelper.ObserveCollectionPropertyChanges(_target);
        _serializer = new(ApplyChange, Rebuild, IsStopped);
        inner.Storage.CollectionChanged += OnInnerChanged;
        _serializer.Rebuild();
    }

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<TOut> Items { get; }

    /// <inheritdoc/>
    public BatchObservableCollection<TOut> Storage => _target;

    /// <inheritdoc/>
    public int ResetLimit
    {
        get => _target.ResetLimit;
        set
        {
            _target.ResetLimit = value;
            _inner.ResetLimit = value;
        }
    }

    /// <inheritdoc/>
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges { get; }

    /// <inheritdoc/>
    public void Refresh()
    {
        _inner.Refresh();
        _serializer.Rebuild();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _inner.Storage.CollectionChanged -= OnInnerChanged;
        _inner.Dispose();
    }

    /// <summary>Passes one change of the fused query's output to the serializer.</summary>
    /// <param name="sender">The output collection.</param>
    /// <param name="e">The change.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnInnerChanged(object? sender, NotifyCollectionChangedEventArgs e) => _serializer.Handle(e);

    /// <summary>Tells whether the view was disposed.</summary>
    /// <returns><see langword="true"/> when it was.</returns>
    private bool IsStopped() => Volatile.Read(ref _disposed) != 0;

    /// <summary>Applies one change of the fused query's output.</summary>
    /// <param name="e">The change.</param>
    /// <returns><see langword="false"/> when the change names positions the view does not hold, so it must be rebuilt.</returns>
    private bool ApplyChange(NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is { } added && e.NewStartingIndex >= 0 && e.NewStartingIndex <= _target.Count:
            {
                for (var i = 0; i < added.Count; i++)
                {
                    _target.Insert(e.NewStartingIndex + i, _project((T)added[i]!));
                }

                return true;
            }

            case NotifyCollectionChangedAction.Remove when e.OldItems is { } removed && e.OldStartingIndex >= 0 && e.OldStartingIndex + removed.Count <= _target.Count:
            {
                for (var i = removed.Count - 1; i >= 0; i--)
                {
                    _target.RemoveAt(e.OldStartingIndex + i);
                }

                return true;
            }

            case NotifyCollectionChangedAction.Replace when e.NewItems is { Count: 1 } replaced && (uint)e.NewStartingIndex < (uint)_target.Count:
            {
                _target[e.NewStartingIndex] = _project((T)replaced[0]!);
                return true;
            }

            case NotifyCollectionChangedAction.Move when (uint)e.OldStartingIndex < (uint)_target.Count && (uint)e.NewStartingIndex < (uint)_target.Count:
            {
                _target.Move(e.OldStartingIndex, e.NewStartingIndex);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Rebuilds the projected items from the fused query's output.</summary>
    private void Rebuild()
    {
        var items = _inner.Storage.CopySnapshot();
        _rebuilt.Clear();
        for (var i = 0; i < items.Length; i++)
        {
            _rebuilt.Add(_project(items[i]));
        }

        _target.ReconcileTo(_rebuilt);
        _rebuilt.Clear();
    }
}
