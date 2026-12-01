// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Maintains the fused view of a query over a versioned, ordered source. One pump subscribes to the source and keeps an ordered mirror; the
/// entries of that mirror feed one sequence that applies the filters, projections, ordering and window.
/// </summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveListEngine<TRaw, T> : IViewMirrorSink<TRaw>, ILiveViewCore<T>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Drains retained source notifications into this engine.</summary>
    private readonly ViewMirrorPump<TRaw> _pump;

    /// <summary>Creates and compares entries.</summary>
    private readonly LiveBinding<TRaw, T> _binding;

    /// <summary>One entry per source item, aligned with the pump's mirror.</summary>
    private readonly List<LiveEntry<TRaw, T>> _entries = [];

    /// <summary>The included entries in output order and the collection that exposes them.</summary>
    private readonly LiveSequence<TRaw, T> _sequence;

    /// <summary>Follows observable windows, or <see langword="null"/>.</summary>
    private readonly LiveWindowDriver? _driver;

    /// <summary>Whether the query orders its items.</summary>
    private readonly bool _ordered;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="LiveListEngine{TRaw, T}"/> class.</summary>
    /// <param name="source">The source to project.</param>
    /// <param name="binding">Creates and compares entries.</param>
    /// <param name="shape">The ordering and window.</param>
    internal LiveListEngine(IReactiveSource<TRaw> source, LiveBinding<TRaw, T> binding, in LiveShape<T> shape)
    {
        _binding = binding;
        _ordered = shape.Order is not null;
        _pump = new(source);
        var skip = shape.Window.Skip;
        var take = shape.Window.Take;
        if (shape.Window.HasSources)
        {
            _driver = new(shape.Window, _pump.RequestDrain);
            _driver.Start();
            _ = _driver.TryTakePending(out _, out _);
            _driver.Current(out skip, out take);
        }

        _sequence = new(shape.Order, skip, take, _entries);
        CollectionChanges = FacadeNotificationHelper.ObserveCollectionChanges(_sequence.Target);
        MirrorReset();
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
    public IObservable<NotifyCollectionChangedEventArgs> CollectionChanges { get; }

    /// <inheritdoc/>
    public IObservable<PropertyChangedEventArgs> PropertyChanges => _pump.PropertyChanges;

    /// <summary>Gets the retained notifications and ordered source mirror.</summary>
    private ViewChangeBuffer<TRaw> Buffer => _pump.Buffer;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _driver?.Dispose();
        _pump.Dispose();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Refresh() => _pump.Refresh();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchStarted(int size) => _sequence.BeginBatch(size);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchEnded() => _sequence.EndBatch();

    /// <inheritdoc/>
    public void ItemsInserted(int index, int count)
    {
        if (count > BatchObservableCollection<T>.ResetThreshold)
        {
            MirrorReset();
            return;
        }

        var items = Buffer.Items;
        for (var i = index; i < index + count; i++)
        {
            _entries.Insert(i, _binding.CreateEntry(items[i]));
        }

        for (var i = index; i < index + count; i++)
        {
            var entry = _entries[i];
            if (entry.Evaluate())
            {
                _sequence.Insert(entry, i);
            }
        }
    }

    /// <inheritdoc/>
    public void ItemRemoved(int index, TRaw item)
    {
        var entry = _entries[index];
        if (entry.Included)
        {
            _sequence.Remove(entry, index);
        }

        _entries.RemoveAt(index);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemReplaced(int index, TRaw previous, TRaw current) =>
        Reevaluate(index, current, ItemComparison.SameItem(previous, current));

    /// <inheritdoc/>
    public void ItemMoved(int oldIndex, int newIndex, TRaw item)
    {
        var entry = _entries[oldIndex];
        if (!entry.Included)
        {
            MoveEntry(oldIndex, newIndex, entry);
            return;
        }

        if (_ordered)
        {
            _sequence.Remove(entry, oldIndex);
            MoveEntry(oldIndex, newIndex, entry);
            _sequence.Insert(entry, newIndex);
            return;
        }

        var oldPosition = _sequence.IncludedBefore(oldIndex);
        MoveEntry(oldIndex, newIndex, entry);
        var newPosition = _sequence.IncludedBefore(newIndex);
        if (newPosition != oldPosition)
        {
            _sequence.MoveItem(oldPosition, newPosition);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemRefreshed(int index, TRaw item) => Reevaluate(index, item, revalidate: true);

    /// <inheritdoc/>
    public void MirrorCleared()
    {
        _sequence.Clear();
        _entries.Clear();
    }

    /// <inheritdoc/>
    public void MirrorReset()
    {
        var items = Buffer.Items;
        _entries.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            _entries.Add(_binding.CreateEntry(items[i]));
        }

        _sequence.Rebuild(_entries);
    }

    /// <summary>Starts observing the source.</summary>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    internal void Start(TimeSpan throttle, ISequencer scheduler)
    {
        _pump.Start(this, throttle, scheduler, ApplyQueued, HasQueued, coverSubscriptionGap: true);

        // A window value that arrived before the pump could schedule a drain would wait for the next source change.
        if (HasQueued())
        {
            _pump.RequestDrain();
        }
    }

    /// <summary>Applies a queued window change.</summary>
    /// <returns><see langword="true"/> when the window changed.</returns>
    private bool ApplyQueued()
    {
        if (_driver is null || !_driver.TryTakePending(out var skip, out var take))
        {
            return false;
        }

        _sequence.SetWindow(skip, take);
        return true;
    }

    /// <summary>Gets whether a window change is queued.</summary>
    /// <returns><see langword="true"/> when a change is waiting.</returns>
    private bool HasQueued() => _driver?.HasPending == true;

    /// <summary>Evaluates a source item again and swaps it into the sequence at a mirror position.</summary>
    /// <param name="index">The mirror index.</param>
    /// <param name="current">The source item now at the index.</param>
    /// <param name="revalidate">Whether the old entry's sort position cannot be trusted.</param>
    private void Reevaluate(int index, TRaw current, bool revalidate)
    {
        var old = _entries[index];
        var replacement = _binding.CreateEntry(current);
        var passes = replacement.Evaluate();
        _sequence.Replace(old, replacement, index, revalidate, passes);
        _entries[index] = replacement;
    }

    /// <summary>Moves an entry within the mirror.</summary>
    /// <param name="oldIndex">The old mirror index.</param>
    /// <param name="newIndex">The new mirror index.</param>
    /// <param name="entry">The entry.</param>
    private void MoveEntry(int oldIndex, int newIndex, LiveEntry<TRaw, T> entry)
    {
        _entries.RemoveAt(oldIndex);
        _entries.Insert(newIndex, entry);
    }
}
