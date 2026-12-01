// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Maintains an ordered, filtered projection of a reactive list from its retained notifications.</summary>
/// <typeparam name="T">The non-nullable element type.</typeparam>
internal sealed class FilteredViewEngine<T> : IViewMirrorSink<T>, IDisposable
    where T : notnull
{
    /// <summary>Drains retained source notifications into this engine.</summary>
    private readonly ViewMirrorPump<T> _pump;

    /// <summary>Whether each mirror item is currently part of the projection.</summary>
    private readonly List<bool> _flags = [];

    /// <summary>The observable stream of collection-change notifications, created when something first asks for it.</summary>
    private IObservable<NotifyCollectionChangedEventArgs>? _collectionChanges;

    /// <summary>The active filter.</summary>
    private Func<T, bool> _filter;

    /// <summary>The filter waiting to be applied by the next drain.</summary>
    private Func<T, bool>? _pendingFilter;

    /// <summary>Whether a batch of structural changes is being applied.</summary>
    private bool _inBatch;

    /// <summary>The mirror index of the last removal in the batch, or -1 when there is none.</summary>
    private int _cursorIndex = -1;

    /// <summary>The number of included items before <see cref="_cursorIndex"/>.</summary>
    private int _cursorPosition;

    /// <summary>Initializes a new instance of the <see cref="FilteredViewEngine{T}"/> class.</summary>
    /// <param name="source">The source to project.</param>
    /// <param name="filter">The initial filter.</param>
    internal FilteredViewEngine(IReactiveSource<T> source, Func<T, bool> filter)
    {
        ArgumentExceptionHelper.ThrowIfNull(filter);

        _filter = filter;
        _pump = new(source);
        Filtered = new() { Gate = _pump.Gate };
        Items = new(Filtered);
        try
        {
            // Nobody can listen yet, so the first fill raises no events.
            var matched = EvaluateMirror();
            Filtered.Populate(Project(matched));
        }
        catch
        {
            // The constructor throws, so nobody else can dispose the source subscription.
            _pump.Dispose();
            throw;
        }
    }

    /// <summary>Gets the observable stream of collection-change notifications.</summary>
    internal IObservable<NotifyCollectionChangedEventArgs> CollectionChanges =>
        _collectionChanges ??= FacadeNotificationHelper.ObserveCollectionChanges(Filtered);

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    internal IObservable<PropertyChangedEventArgs> PropertyChanges => _pump.PropertyChanges;

    /// <summary>Gets the read-only projection.</summary>
    internal ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the mutable projection.</summary>
    internal BatchObservableCollection<T> Filtered { get; }

    /// <summary>Gets the retained notifications and ordered source mirror.</summary>
    private ViewChangeBuffer<T> Buffer => _pump.Buffer;

    /// <summary>Stops observing and releases retained notifications.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _pump.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchStarted(int size)
    {
        _inBatch = true;
        _cursorIndex = -1;
        Filtered.BeginBatch(size);
    }

    /// <inheritdoc/>
    public void BatchEnded()
    {
        _inBatch = false;
        _cursorIndex = -1;
        Filtered.EndBatch();
    }

    /// <inheritdoc/>
    public void ItemsInserted(int index, int count)
    {
        _cursorIndex = -1;
        if (count == 1)
        {
            _flags.Insert(index, false);
        }
        else
        {
            _flags.InsertRange(index, new bool[count]);
        }

        // Every flag in the inserted range is still clear, so each included item lands right after the previous one.
        var position = IncludedBefore(index);
        for (var i = index; i < index + count; i++)
        {
            var item = Buffer.Items[i];
            if (!_filter(item))
            {
                continue;
            }

            _flags[i] = true;
            Filtered.Insert(position, item);
            position++;
        }
    }

    /// <inheritdoc/>
    public void ItemRemoved(int index, T item)
    {
        if (_flags[index])
        {
            Filtered.RemoveAt(PositionForRemoval(index));
        }

        _flags.RemoveAt(index);
    }

    /// <inheritdoc/>
    public void ItemReplaced(int index, T previous, T current)
    {
        var included = false;
        try
        {
            included = _filter(current);
        }
        finally
        {
            SetMembership(index, current, included);
        }
    }

    /// <inheritdoc/>
    public void ItemMoved(int oldIndex, int newIndex, T item)
    {
        var included = _flags[oldIndex];
        var oldPosition = included ? IncludedBefore(oldIndex) : -1;
        _flags.RemoveAt(oldIndex);
        _flags.Insert(newIndex, included);
        if (!included)
        {
            return;
        }

        var newPosition = IncludedBefore(newIndex);
        if (newPosition != oldPosition)
        {
            Filtered.Move(oldPosition, newPosition);
        }
    }

    /// <inheritdoc/>
    public void ItemRefreshed(int index, T item)
    {
        var included = false;
        try
        {
            included = _filter(item);
        }
        finally
        {
            SetMembership(index, item, included);
        }
    }

    /// <inheritdoc/>
    public void MirrorCleared()
    {
        _flags.Clear();
        Filtered.Clear();
    }

    /// <inheritdoc/>
    public void MirrorReset()
    {
        var matched = EvaluateMirror();
        Filtered.ReconcileTo(Project(matched));
    }

    /// <summary>Queues a filter replacement.</summary>
    /// <param name="filter">The new filter.</param>
    internal void SetFilter(Func<T, bool> filter)
    {
        Volatile.Write(ref _pendingFilter, filter);
        _pump.RequestDrain();
    }

    /// <summary>Starts observing the source.</summary>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Start(TimeSpan throttle, ISequencer scheduler) =>
        _pump.Start(this, throttle, scheduler, ApplyQueuedChanges, HasQueuedChanges, coverSubscriptionGap: true);

    /// <summary>Rebuilds the projection from the live source on the calling thread.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Refresh() => _pump.Refresh();

    /// <summary>Applies a queued filter replacement.</summary>
    /// <returns><see langword="true"/> when the projection changed.</returns>
    private bool ApplyQueuedChanges()
    {
        // The plain read keeps the exchange, which is a full fence, off every drain that has no filter queued.
        if (Volatile.Read(ref _pendingFilter) is null || Interlocked.Exchange(ref _pendingFilter, null) is not { } filter)
        {
            return false;
        }

        _filter = filter;
        ApplyFilterToMirror();
        return true;
    }

    /// <summary>Gets whether a filter replacement is queued.</summary>
    /// <returns><see langword="true"/> when a filter is waiting.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasQueuedChanges() => Volatile.Read(ref _pendingFilter) is not null;

    /// <summary>Gets the projection position of an item being removed, resuming from the previous removal of the same batch.</summary>
    /// <param name="index">The mirror index of the removed item.</param>
    /// <returns>The projection position of the first included item at or after the index.</returns>
    private int PositionForRemoval(int index)
    {
        if (!_inBatch)
        {
            return IncludedBefore(index);
        }

        // Removing at an index leaves the flags before it untouched, so the count before the last removal still holds.
        var resume = _cursorIndex >= 0 && index >= _cursorIndex;
        var position = resume ? _cursorPosition : IncludedBefore(index);
        for (var i = resume ? _cursorIndex : index; i < index; i++)
        {
            if (_flags[i])
            {
                position++;
            }
        }

        _cursorIndex = index;
        _cursorPosition = position;
        return position;
    }

    /// <summary>Counts the projected items that precede a mirror index.</summary>
    /// <param name="index">The mirror index.</param>
    /// <returns>The projection position of the first included item at or after the index.</returns>
    private int IncludedBefore(int index)
    {
        var count = _flags.Count;
        var result = 0;
        if (index <= count >> 1)
        {
            for (var i = 0; i < index; i++)
            {
                if (_flags[i])
                {
                    result++;
                }
            }

            return result;
        }

        var after = 0;
        for (var i = index; i < count; i++)
        {
            if (_flags[i])
            {
                after++;
            }
        }

        return Filtered.Count - after;
    }

    /// <summary>Updates one mirror item's membership and the projection to match.</summary>
    /// <param name="index">The mirror index.</param>
    /// <param name="item">The current item.</param>
    /// <param name="included">Whether the item should be projected.</param>
    private void SetMembership(int index, T item, bool included)
    {
        var was = _flags[index];
        if (was && included)
        {
            Filtered[IncludedBefore(index)] = item;
        }
        else if (was)
        {
            Filtered.RemoveAt(IncludedBefore(index));
            _flags[index] = false;
        }
        else if (included)
        {
            var position = IncludedBefore(index);
            _flags[index] = true;
            Filtered.Insert(position, item);
        }
    }

    /// <summary>Re-evaluates the filter for every mirror item and edits the projection in place.</summary>
    private void ApplyFilterToMirror()
    {
        var items = Buffer.Items;
        var newFlags = new bool[items.Count];
        var flips = 0;
        for (var i = 0; i < items.Count; i++)
        {
            newFlags[i] = _filter(items[i]);
            if (newFlags[i] != _flags[i])
            {
                flips++;
            }
        }

        if (flips > Filtered.ResetLimit)
        {
            _flags.Clear();
            _flags.AddRange(newFlags);
            Filtered.ReplaceAll(Project(Filtered.Count));
            return;
        }

        var position = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var was = _flags[i];
            if (was && newFlags[i])
            {
                position++;
            }
            else if (was)
            {
                Filtered.RemoveAt(position);
            }
            else if (newFlags[i])
            {
                Filtered.Insert(position, items[i]);
                position++;
            }

            _flags[i] = newFlags[i];
        }
    }

    /// <summary>Evaluates the filter for every mirror item and records the result.</summary>
    /// <returns>The number of items that pass the filter.</returns>
    private int EvaluateMirror()
    {
        var items = Buffer.Items;
        _flags.Clear();
        ListCompat.EnsureCapacity(_flags, items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            _flags.Add(false);
        }

        var matched = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var included = _filter(items[i]);
            _flags[i] = included;
            if (included)
            {
                matched++;
            }
        }

        return matched;
    }

    /// <summary>Builds the projected sequence from the mirror and flags.</summary>
    /// <param name="capacity">The number of included items.</param>
    /// <returns>The included items in source order.</returns>
    private List<T> Project(int capacity)
    {
        var items = Buffer.Items;
        var result = new List<T>(capacity);
        for (var i = 0; i < items.Count; i++)
        {
            if (_flags[i])
            {
                result.Add(items[i]);
            }
        }

        return result;
    }
}
