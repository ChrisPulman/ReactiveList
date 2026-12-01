// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Maintains the fused view of a query over an unordered source such as a sharded collection. One stream projection subscribes to the source,
/// closes the snapshot gap and confirms its copy; the included entries it holds feed one sequence that applies ordering and the window.
/// </summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveSetEngine<TRaw, T> : ILiveViewCore<T>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Observes the source and holds the included entries.</summary>
    private readonly StreamProjection<TRaw, LiveEntry<TRaw, T>> _projection;

    /// <summary>The rules the projection was created with.</summary>
    private readonly ProjectionRules<LiveEntry<TRaw, T>> _rules;

    /// <summary>The included entries in output order and the collection that exposes them.</summary>
    private readonly LiveSequence<TRaw, T> _sequence;

    /// <summary>Follows observable windows, or <see langword="null"/>.</summary>
    private readonly LiveWindowDriver? _driver;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="LiveSetEngine{TRaw, T}"/> class and starts observing the source.</summary>
    /// <param name="source">The source to project.</param>
    /// <param name="binding">Creates and compares entries.</param>
    /// <param name="shape">The ordering and window.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    internal LiveSetEngine(
        IReactiveSource<TRaw> source,
        LiveBinding<TRaw, T> binding,
        in LiveShape<T> shape,
        TimeSpan throttle,
        ISequencer scheduler)
    {
        _rules = ViewSourceRules.Create(
            source,
            binding.CreateEntry,
            LiveBinding<TRaw, T>.Matches,
            binding.SameRaw is null ? null : binding.SameEntry,
            previousIsReliable: binding.SameRaw is null);
        _projection = new(source, binding.CreateEntry, _rules, "Count");
        var skip = shape.Window.Skip;
        var take = shape.Window.Take;
        if (shape.Window.HasSources)
        {
            _driver = new(shape.Window, RequestApply);
            _driver.Start();
            _ = _driver.TryTakePending(out _, out _);
            _driver.Current(out skip, out take);
        }

        _sequence = new(shape.Order, skip, take, null);
        _projection.Target.CollectionChanged += OnTargetChanged;
        _projection.StartFromSource(throttle, scheduler);
    }

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<T> Items => _sequence.Items;

    /// <inheritdoc/>
    public BatchObservableCollection<T> Storage => _sequence.Target;

    /// <inheritdoc/>
    public int ResetLimit
    {
        get => _sequence.Target.ResetLimit;
        set => _sequence.Target.ResetLimit = value;
    }

    /// <inheritdoc/>
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges =>
        FacadeNotificationHelper.ObserveCollectionChanges(_sequence.Target);

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges => _projection.PropertyChanges;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _driver?.Dispose();
        _projection.Target.CollectionChanged -= OnTargetChanged;
        _projection.Dispose();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _projection.Refresh();

    /// <summary>Queues a rebuild so the next drain applies a window change.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RequestApply() => _projection.SetRules(_rules);

    /// <summary>Applies a window change that is waiting.</summary>
    private void ApplyPendingWindow()
    {
        if (_driver is not null && _driver.TryTakePending(out var skip, out var take))
        {
            _sequence.SetWindow(skip, take);
        }
    }

    /// <summary>Mirrors one change of the projection's entries into the sequence.</summary>
    /// <param name="sender">The projection's collection.</param>
    /// <param name="e">The change.</param>
    private void OnTargetChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ApplyPendingWindow();
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
        {
            for (var i = 0; i < e.NewItems.Count; i++)
            {
                var entry = (LiveEntry<TRaw, T>)e.NewItems[i]!;
                entry.Resolve();
                entry.Included = false;
                _sequence.Insert(entry, e.NewStartingIndex + i);
            }
        }
        else if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems is not null)
        {
            for (var i = e.OldItems.Count - 1; i >= 0; i--)
            {
                _sequence.Remove((LiveEntry<TRaw, T>)e.OldItems[i]!, e.OldStartingIndex + i);
            }
        }
        else if (e.Action == NotifyCollectionChangedAction.Replace && e.OldItems is not null && e.NewItems is not null)
        {
            var replacement = (LiveEntry<TRaw, T>)e.NewItems[0]!;
            replacement.Resolve();
            replacement.Included = false;
            _sequence.Replace((LiveEntry<TRaw, T>)e.OldItems[0]!, replacement, e.NewStartingIndex, revalidate: false, replacementPasses: true);
        }
        else
        {
            _sequence.Rebuild(_projection.Target);
        }
    }
}
