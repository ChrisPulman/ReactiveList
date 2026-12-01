// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Keeps the entries a query includes in output order and mirrors the window of them into the collection a view exposes.
/// Ties keep source order when a source mirror is supplied and arrival order otherwise.
/// </summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveSequence<TRaw, T>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>The included entries in output order.</summary>
    private readonly List<LiveEntry<TRaw, T>> _items = [];

    /// <summary>Every entry of the source in source order, or <see langword="null"/> when the source has no order.</summary>
    private readonly List<LiveEntry<TRaw, T>>? _mirror;

    /// <summary>The ordering, or <see langword="null"/> for source order.</summary>
    private readonly IComparer<T>? _order;

    /// <summary>The entry ordering used for stable sorts.</summary>
    private readonly LiveEntryComparer<TRaw, T>? _entryComparer;

    /// <summary>Reusable buffer for the exposed slice.</summary>
    private readonly List<T> _slice = [];

    /// <summary>The number of leading items left out.</summary>
    private int _skip;

    /// <summary>The most items exposed, or -1 for all.</summary>
    private int _take;

    /// <summary>Whether a window is being changed by a batch.</summary>
    private bool _windowBatch;

    /// <summary>Whether the window must be reconciled when the batch ends.</summary>
    private bool _windowSyncPending;

    /// <summary>Initializes a new instance of the <see cref="LiveSequence{TRaw, T}"/> class.</summary>
    /// <param name="order">The ordering, or <see langword="null"/> for source order.</param>
    /// <param name="skip">The number of leading items left out.</param>
    /// <param name="take">The most items exposed, or -1 for all.</param>
    /// <param name="mirror">Every entry of the source in source order, or <see langword="null"/> when the source has no order.</param>
    internal LiveSequence(IComparer<T>? order, int skip, int take, List<LiveEntry<TRaw, T>>? mirror)
    {
        _order = order;
        _entryComparer = order is null ? null : new LiveEntryComparer<TRaw, T>(order);
        _skip = skip;
        _take = take;
        _mirror = mirror;
        Target = new(synchronizeReads: true);
        Items = new(Target);
    }

    /// <summary>Gets the collection a view exposes.</summary>
    internal BatchObservableCollection<T> Target { get; }

    /// <summary>Gets the read-only wrapper of <see cref="Target"/>.</summary>
    internal ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the number of included entries before windowing.</summary>
    internal int Count => _items.Count;

    /// <summary>Gets a value indicating whether the window leaves anything out.</summary>
    private bool IsWindowed => _skip > 0 || _take >= 0;

    /// <summary>Starts applying a source batch.</summary>
    /// <param name="size">The number of mutations in the batch.</param>
    internal void BeginBatch(int size)
    {
        Target.BeginBatch(size);
        _windowBatch = size > 1 && IsWindowed;
    }

    /// <summary>Publishes the final window and closes the batch.</summary>
    internal void EndBatch()
    {
        _windowBatch = false;
        try
        {
            if (_windowSyncPending)
            {
                _windowSyncPending = false;
                Sync();
            }
        }
        finally
        {
            Target.EndBatch();
        }
    }

    /// <summary>Counts the included mirror entries before a mirror index.</summary>
    /// <param name="index">The mirror index.</param>
    /// <returns>The sequence position of the first included entry at or after the index.</returns>
    internal int IncludedBefore(int index)
    {
        var mirror = _mirror!;
        var count = mirror.Count;
        index = Math.Min(index, count);
        if (index <= count >> 1)
        {
            var result = 0;
            for (var i = 0; i < index; i++)
            {
                if (mirror[i].Included)
                {
                    result++;
                }
            }

            return result;
        }

        var after = 0;
        for (var i = index; i < count; i++)
        {
            if (mirror[i].Included)
            {
                after++;
            }
        }

        return _items.Count - after;
    }

    /// <summary>Changes the window and updates the exposed collection.</summary>
    /// <param name="skip">The number of leading items left out.</param>
    /// <param name="take">The most items exposed, or -1 for all.</param>
    internal void SetWindow(int skip, int take)
    {
        var oldSkip = _skip;
        var oldTake = _take;
        _skip = skip;
        _take = take;
        if (_windowBatch || _windowSyncPending || !TrySlide(oldSkip, oldTake))
        {
            Sync();
        }
    }

    /// <summary>Adds an entry that passed the query.</summary>
    /// <param name="entry">The entry, which must not be marked included yet.</param>
    /// <param name="index">The mirror index of the entry, or the position among included entries for sources without order.</param>
    internal void Insert(LiveEntry<TRaw, T> entry, int index)
    {
        var position = InsertionPosition(entry, index);
        entry.Included = true;
        _items.Insert(position, entry);
        if (IsWindowed)
        {
            Sync();
        }
        else
        {
            Target.Insert(position, entry.Value);
        }
    }

    /// <summary>Removes an included entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The mirror index of the entry, or its position for sources without order.</param>
    internal void Remove(LiveEntry<TRaw, T> entry, int index)
    {
        var position = Locate(entry, index);
        entry.Included = false;
        if (position < 0)
        {
            return;
        }

        _items.RemoveAt(position);
        if (IsWindowed)
        {
            Sync();
        }
        else
        {
            Target.RemoveAt(position);
        }
    }

    /// <summary>Replaces the entry at a source position.</summary>
    /// <param name="old">The entry that is leaving.</param>
    /// <param name="replacement">The entry that takes its place, which must not be marked included yet.</param>
    /// <param name="index">The mirror index of the entry, or its position for sources without order.</param>
    /// <param name="revalidate">Whether the old entry's sort position cannot be trusted because its item may have changed in place.</param>
    /// <param name="replacementPasses">Whether the replacement belongs in the query.</param>
    internal void Replace(LiveEntry<TRaw, T> old, LiveEntry<TRaw, T> replacement, int index, bool revalidate, bool replacementPasses)
    {
        if (old.Included && replacementPasses)
        {
            ReplaceIncluded(old, replacement, index, revalidate);
            return;
        }

        if (old.Included)
        {
            Remove(old, index);
        }
        else if (replacementPasses)
        {
            Insert(replacement, index);
        }
    }

    /// <summary>Moves an included entry between sequence positions.</summary>
    /// <param name="from">The old position.</param>
    /// <param name="to">The new position.</param>
    internal void MoveItem(int from, int to)
    {
        var entry = _items[from];
        _items.RemoveAt(from);
        _items.Insert(to, entry);
        if (IsWindowed)
        {
            Sync();
        }
        else
        {
            Target.Move(from, to);
        }
    }

    /// <summary>Empties the sequence.</summary>
    internal void Clear()
    {
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].Included = false;
        }

        _items.Clear();
        Target.Clear();
    }

    /// <summary>Rebuilds the sequence from entries in source order.</summary>
    /// <param name="entries">The entries.</param>
    internal void Rebuild(IReadOnlyList<LiveEntry<TRaw, T>> entries)
    {
        _items.Clear();
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            entry.Resolve();
            if (entry.Included)
            {
                _items.Add(entry);
            }
        }

        if (_entryComparer is not null)
        {
            var array = _items.ToArray();
            StableMergeSort.Sort(array, _entryComparer);
            _items.Clear();
            _items.AddRange(array);
        }

        Sync();
    }

    /// <summary>Replaces one included entry with another.</summary>
    /// <param name="old">The entry that is leaving.</param>
    /// <param name="replacement">The entry that takes its place.</param>
    /// <param name="index">The mirror index or position.</param>
    /// <param name="revalidate">Whether the sort position of the old entry cannot be trusted.</param>
    private void ReplaceIncluded(LiveEntry<TRaw, T> old, LiveEntry<TRaw, T> replacement, int index, bool revalidate)
    {
        var position = Locate(old, index);
        if (position < 0)
        {
            old.Included = false;
            Insert(replacement, index);
            return;
        }

        if (_order is null || (!revalidate && _order.Compare(old.Value, replacement.Value) == 0))
        {
            old.Included = false;
            replacement.Included = true;
            _items[position] = replacement;
            if (IsWindowed)
            {
                Sync();
            }
            else
            {
                Target[position] = replacement.Value;
            }

            return;
        }

        Remove(old, index);
        Insert(replacement, index);
    }

    /// <summary>Finds where a new entry belongs.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The mirror index, or the position for sources without order.</param>
    /// <returns>The sequence position.</returns>
    private int InsertionPosition(LiveEntry<TRaw, T> entry, int index)
    {
        if (_order is null)
        {
            return _mirror is null ? Math.Min(index, _items.Count) : IncludedBefore(index);
        }

        var value = entry.Value;
        var upper = Bound(value, orEqual: true);
        if (_mirror is null)
        {
            return upper;
        }

        var lower = Bound(value, orEqual: false);
        return lower == upper ? upper : lower + TiesBefore(entry, index);
    }

    /// <summary>Counts the included source entries before an index that tie with an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The mirror index.</param>
    /// <returns>The number of ties that precede the entry in source order.</returns>
    private int TiesBefore(LiveEntry<TRaw, T> entry, int index)
    {
        var mirror = _mirror!;
        var order = _order!;
        var count = 0;
        var limit = Math.Min(index, mirror.Count);
        for (var i = 0; i < limit; i++)
        {
            var other = mirror[i];
            if (other.Included && !ReferenceEquals(other, entry) && order.Compare(other.Value, entry.Value) == 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Binary-searches the ordered entries.</summary>
    /// <param name="value">The value to place.</param>
    /// <param name="orEqual">Whether equal entries count as smaller, giving the position after the ties.</param>
    /// <returns>The first position whose entry is not smaller than the value, or larger than it when <paramref name="orEqual"/> is set.</returns>
    private int Bound(T value, bool orEqual)
    {
        var order = _order!;
        var low = 0;
        var high = _items.Count;
        while (low < high)
        {
            var middle = low + ((high - low) >> 1);
            var comparison = order.Compare(_items[middle].Value, value);
            if (comparison < 0 || (orEqual && comparison == 0))
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Finds an included entry by identity.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The mirror index, or the position for sources without order.</param>
    /// <returns>The sequence position, or -1.</returns>
    private int Locate(LiveEntry<TRaw, T> entry, int index)
    {
        var guessed = LocateByOrder(entry, index);
        if (guessed >= 0)
        {
            return guessed;
        }

        for (var i = 0; i < _items.Count; i++)
        {
            if (ReferenceEquals(_items[i], entry))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Finds an included entry cheaply from its source position or its sort position.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The mirror index, or the position for sources without order.</param>
    /// <returns>The sequence position, or -1 when the cheap lookup does not find it.</returns>
    private int LocateByOrder(LiveEntry<TRaw, T> entry, int index)
    {
        if (_order is null)
        {
            var guess = _mirror is null ? index : IncludedBefore(index);
            return (uint)guess < (uint)_items.Count && ReferenceEquals(_items[guess], entry) ? guess : -1;
        }

        var value = entry.Value;
        for (var i = Bound(value, orEqual: false); i < _items.Count && _order.Compare(_items[i].Value, value) == 0; i++)
        {
            if (ReferenceEquals(_items[i], entry))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Moves the exposed collection to a new window by removing the items that left it and adding the items that entered it.</summary>
    /// <param name="oldSkip">The skip the exposed collection reflects.</param>
    /// <param name="oldTake">The take the exposed collection reflects.</param>
    /// <returns><see langword="false"/> when the windows share no item or differ too much, so the exposed collection must be reconciled instead.</returns>
    private bool TrySlide(int oldSkip, int oldTake)
    {
        var count = _items.Count;
        LiveWindow.Range(oldSkip, oldTake, count, out var oldStart, out var oldEnd);
        LiveWindow.Range(_skip, _take, count, out var newStart, out var newEnd);
        var sharedStart = Math.Max(oldStart, newStart);
        var sharedEnd = Math.Min(oldEnd, newEnd);
        if (sharedEnd <= sharedStart || Target.Count != oldEnd - oldStart)
        {
            return false;
        }

        var removedFront = sharedStart - oldStart;
        var removedBack = oldEnd - sharedEnd;
        var addedFront = sharedStart - newStart;
        var addedBack = newEnd - sharedEnd;
        if (removedFront + removedBack + addedFront + addedBack > Math.Min(BatchObservableCollection<T>.ResetThreshold, Target.ResetLimit))
        {
            return false;
        }

        for (var i = 0; i < removedBack; i++)
        {
            Target.RemoveAt(Target.Count - 1);
        }

        for (var i = 0; i < removedFront; i++)
        {
            Target.RemoveAt(0);
        }

        for (var i = addedFront - 1; i >= 0; i--)
        {
            Target.Insert(0, _items[newStart + i].Value);
        }

        for (var i = 0; i < addedBack; i++)
        {
            Target.Add(_items[sharedEnd + i].Value);
        }

        return true;
    }

    /// <summary>Makes the exposed collection hold the window of the sequence.</summary>
    private void Sync()
    {
        if (_windowBatch)
        {
            // Intermediate slices are not changes to the window of the committed source batch.
            _windowSyncPending = true;
            return;
        }

        _slice.Clear();
        var end = _take < 0 ? _items.Count : (int)Math.Min((long)_items.Count, (long)_skip + _take);
        for (var i = _skip; i < end; i++)
        {
            _slice.Add(_items[i].Value);
        }

        Target.ReconcileTo(_slice);
    }
}
