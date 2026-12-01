// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Maintains a sorted projection of a reactive list. Equal items keep arrival order when inserted and source order when rebuilt.</summary>
/// <typeparam name="T">The non-nullable element type.</typeparam>
internal sealed class SortedViewEngine<T> : IViewMirrorSink<T>, IDisposable
    where T : notnull
{
    /// <summary>Drains retained source notifications into this engine.</summary>
    private readonly ViewMirrorPump<T> _pump;

    /// <summary>The comparer that orders the projection.</summary>
    private readonly IComparer<T> _comparer;

    /// <summary>The observable stream of collection-change notifications, created when something first asks for it.</summary>
    private IObservable<NotifyCollectionChangedEventArgs>? _collectionChanges;

    /// <summary>Initializes a new instance of the <see cref="SortedViewEngine{T}"/> class.</summary>
    /// <param name="source">The source to project.</param>
    /// <param name="comparer">The comparer that orders the projection.</param>
    internal SortedViewEngine(IReactiveSource<T> source, IComparer<T> comparer)
    {
        ArgumentExceptionHelper.ThrowIfNull(comparer);

        _comparer = comparer;
        _pump = new(source);
        Sorted = new() { Gate = _pump.Gate };
        Items = new(Sorted);
        try
        {
            // Nobody can listen yet, so the first fill raises no events.
            Sorted.Populate(SortMirror());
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
        _collectionChanges ??= FacadeNotificationHelper.ObserveCollectionChanges(Sorted);

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    internal IObservable<PropertyChangedEventArgs> PropertyChanges => _pump.PropertyChanges;

    /// <summary>Gets the read-only projection.</summary>
    internal ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the mutable projection.</summary>
    internal BatchObservableCollection<T> Sorted { get; }

    /// <summary>Gets the retained notifications and ordered source mirror.</summary>
    private ViewChangeBuffer<T> Buffer => _pump.Buffer;

    /// <summary>Stops observing and releases retained notifications.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _pump.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchStarted(int size) => Sorted.BeginBatch(size);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchEnded() => Sorted.EndBatch();

    /// <inheritdoc/>
    public void ItemsInserted(int index, int count)
    {
        if (count > Sorted.ResetLimit)
        {
            MirrorReset();
            return;
        }

        for (var i = index; i < index + count; i++)
        {
            InsertSorted(Buffer.Items[i]);
        }
    }

    /// <inheritdoc/>
    public void ItemRemoved(int index, T item)
    {
        var position = LocateSorted(item);
        if (position >= 0)
        {
            Sorted.RemoveAt(position);
        }
    }

    /// <inheritdoc/>
    public void ItemReplaced(int index, T previous, T current)
    {
        var position = LocateSorted(previous);
        if (position >= 0 && FitsAt(position, current))
        {
            Sorted[position] = current;
            return;
        }

        if (position >= 0)
        {
            Sorted.RemoveAt(position);
        }

        InsertSorted(current);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemMoved(int oldIndex, int newIndex, T item)
    {
    }

    /// <inheritdoc/>
    public void ItemRefreshed(int index, T item)
    {
        var position = LocateSorted(item);
        if (position < 0)
        {
            InsertSorted(item);
            return;
        }

        var after = position + 1 < Sorted.Count ? _comparer.Compare(item, Sorted[position + 1]) : -1;
        var before = position > 0 ? _comparer.Compare(Sorted[position - 1], item) : -1;
        if (after <= 0 && before <= 0)
        {
            return;
        }

        Sorted.RemoveAt(position);
        InsertSorted(item);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MirrorCleared() => Sorted.Clear();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MirrorReset() => Sorted.ReconcileTo([.. SortMirror()]);

    /// <summary>Starts observing the source.</summary>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Start(TimeSpan throttle, ISequencer scheduler) => _pump.Start(this, throttle, scheduler, coverSubscriptionGap: true);

    /// <summary>Rebuilds the projection from the live source on the calling thread.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Refresh() => _pump.Refresh();

    /// <summary>Copies the mirror and sorts the copy.</summary>
    /// <returns>The mirror items in order.</returns>
    private T[] SortMirror()
    {
        var items = Buffer.Items.ToArray();
        StableMergeSort.Sort(items, _comparer);
        return items;
    }

    /// <summary>Checks whether an item can occupy a position without breaking the order against its neighbours.</summary>
    /// <param name="position">The position whose current item is being replaced.</param>
    /// <param name="item">The item that would take the position.</param>
    /// <returns><see langword="true"/> when the neighbours still compare in order.</returns>
    private bool FitsAt(int position, T item) =>
        (position == 0 || _comparer.Compare(Sorted[position - 1], item) <= 0)
        && (position + 1 >= Sorted.Count || _comparer.Compare(item, Sorted[position + 1]) <= 0);

    /// <summary>Inserts an item after every item that compares less than or equal to it.</summary>
    /// <param name="item">The item to insert.</param>
    private void InsertSorted(T item)
    {
        var low = 0;
        var high = Sorted.Count;
        while (low < high)
        {
            var middle = low + ((high - low) >> 1);
            if (_comparer.Compare(Sorted[middle], item) <= 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        Sorted.Insert(low, item);
    }

    /// <summary>Finds an occurrence of the item, using the comparer first and a linear scan when the order is not trustworthy.</summary>
    /// <param name="item">The item to find.</param>
    /// <returns>The projection index, or -1.</returns>
    private int LocateSorted(T item)
    {
        var low = 0;
        var high = Sorted.Count;
        while (low < high)
        {
            var middle = low + ((high - low) >> 1);
            if (_comparer.Compare(Sorted[middle], item) < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        for (var i = low; i < Sorted.Count && _comparer.Compare(Sorted[i], item) == 0; i++)
        {
            if (ItemComparison.SameItem(Sorted[i], item))
            {
                return i;
            }
        }

        for (var i = 0; i < Sorted.Count; i++)
        {
            if (ItemComparison.SameItem(Sorted[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}
