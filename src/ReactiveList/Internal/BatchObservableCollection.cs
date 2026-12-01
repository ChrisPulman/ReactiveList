// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>An observable collection that can replace its contents with a single reset notification.</summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class BatchObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>The number of changed positions above which the live query engine replaces its contents with one reset notification. Views use <see cref="ResetLimit"/>.</summary>
    internal const int ResetThreshold = 32;

    /// <summary>The cached count change notification.</summary>
    private static readonly PropertyChangedEventArgs CountChangedArgs = new(nameof(Count));

    /// <summary>The cached indexer change notification.</summary>
    private static readonly PropertyChangedEventArgs IndexerChangedArgs = new("Item[]");

    /// <summary>The cached reset notification.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>Serializes reads with storage writes for facades that publish snapshots.</summary>
    private readonly Lock? _readGate;

    /// <summary>The captured array, if the current contents have been enumerated.</summary>
    private T[]? _readSnapshot;

    /// <summary>Whether changes are applied without notifications until <see cref="EndBatch"/>.</summary>
    private bool _quiet;

    /// <summary>Whether a change was applied while quiet.</summary>
    private bool _changedWhileQuiet;

    /// <summary>Initializes a new instance of the <see cref="BatchObservableCollection{T}"/> class.</summary>
    internal BatchObservableCollection()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="BatchObservableCollection{T}"/> class.</summary>
    /// <param name="synchronizeReads">Whether the facade can read from other threads.</param>
    internal BatchObservableCollection(bool synchronizeReads) => _readGate = synchronizeReads ? new() : null;

    /// <summary>Gets or sets the number of changes above which one operation raises a single reset instead of one notification per change.</summary>
    internal int ResetLimit { get; set; } = int.MaxValue;

    /// <summary>Copies the items as they exist at one point in time.</summary>
    /// <returns>The copied items.</returns>
    internal T[] CopySnapshot()
    {
        lock (_readGate!)
        {
            return _readSnapshot ??= [.. Items];
        }
    }

    /// <summary>Reads the number of stored items independently of the dispatcher.</summary>
    /// <returns>The number of items.</returns>
    internal int ReadCount()
    {
        lock (_readGate!)
        {
            return Items.Count;
        }
    }

    /// <summary>Reads one stored item independently of the dispatcher.</summary>
    /// <param name="index">The index of the item.</param>
    /// <returns>The item at the index.</returns>
    internal T ReadAt(int index)
    {
        lock (_readGate!)
        {
            return Items[index];
        }
    }

    /// <summary>Starts applying one batch of changes, silently when the batch is larger than <see cref="ResetLimit"/>.</summary>
    /// <param name="size">The number of items in the batch.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BeginBatch(int size) => _quiet = size > ResetLimit;

    /// <summary>Starts applying changes silently until <see cref="EndBatch"/>, for a collection created while a larger batch is being applied.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BeginQuiet() => _quiet = true;

    /// <summary>Finishes a batch and raises the single reset when the batch was applied silently.</summary>
    internal void EndBatch()
    {
        if (!_quiet)
        {
            return;
        }

        _quiet = false;
        if (!_changedWhileQuiet)
        {
            return;
        }

        _changedWhileQuiet = false;
        OnPropertyChanged(CountChangedArgs);
        OnPropertyChanged(IndexerChangedArgs);
        OnCollectionChanged(ResetArgs);
    }

    /// <summary>Edits the collection until it holds the target sequence, replacing it outright when many positions differ.</summary>
    /// <param name="target">The desired contents.</param>
    internal void ReconcileTo(List<T> target)
    {
        var differences = 0;
        var limit = Math.Min(target.Count, Count);
        for (var i = 0; i < limit; i++)
        {
            if (!ItemComparison.SameItem(this[i], target[i]))
            {
                differences++;
            }
        }

        differences += Math.Abs(target.Count - Count);
        if (differences > ResetLimit)
        {
            ReplaceAll(target);
            return;
        }

        for (var i = 0; i < limit; i++)
        {
            if (!ItemComparison.SameItem(this[i], target[i]))
            {
                this[i] = target[i];
            }
        }

        for (var i = limit; i < target.Count; i++)
        {
            Add(target[i]);
        }

        while (Count > target.Count)
        {
            RemoveAt(Count - 1);
        }
    }

    /// <summary>Replaces every element with the supplied items and raises one reset notification.</summary>
    /// <param name="items">The replacement items.</param>
    internal void ReplaceAll(List<T> items)
    {
        CheckReentrancy();
        if (_readGate is not null)
        {
            lock (_readGate)
            {
                _readSnapshot = null;
                ReplaceStorage(items);
            }
        }
        else
        {
            ReplaceStorage(items);
        }

        ReportStorageChange(ResetArgs, countChanged: true);
    }

    /// <inheritdoc/>
    protected override void InsertItem(int index, T item)
    {
        if (_readGate is not null)
        {
            // The base mutation raises events inline. Change only storage under the gate and notify after releasing it.
            CheckReentrancy();
            lock (_readGate)
            {
                Items.Insert(index, item);
                _readSnapshot = null;
            }

            if (!_quiet)
            {
                ReportStorageChange(new(NotifyCollectionChangedAction.Add, item, index), countChanged: true);
                return;
            }

            _changedWhileQuiet = true;
            return;
        }

        if (!_quiet)
        {
            base.InsertItem(index, item);
            return;
        }

        Items.Insert(index, item);
        _changedWhileQuiet = true;
    }

    /// <inheritdoc/>
    protected override void RemoveItem(int index)
    {
        if (_readGate is not null)
        {
            CheckReentrancy();
            T removed;
            lock (_readGate)
            {
                removed = Items[index];
                Items.RemoveAt(index);
                _readSnapshot = null;
            }

            if (!_quiet)
            {
                ReportStorageChange(new(NotifyCollectionChangedAction.Remove, removed, index), countChanged: true);
                return;
            }

            _changedWhileQuiet = true;
            return;
        }

        if (!_quiet)
        {
            base.RemoveItem(index);
            return;
        }

        Items.RemoveAt(index);
        _changedWhileQuiet = true;
    }

    /// <inheritdoc/>
    protected override void SetItem(int index, T item)
    {
        if (_readGate is not null)
        {
            CheckReentrancy();
            T previous;
            lock (_readGate)
            {
                previous = Items[index];
                Items[index] = item;
                _readSnapshot = null;
            }

            if (!_quiet)
            {
                ReportStorageChange(new(NotifyCollectionChangedAction.Replace, item, previous, index), countChanged: false);
                return;
            }

            _changedWhileQuiet = true;
            return;
        }

        if (!_quiet)
        {
            base.SetItem(index, item);
            return;
        }

        Items[index] = item;
        _changedWhileQuiet = true;
    }

    /// <inheritdoc/>
    protected override void MoveItem(int oldIndex, int newIndex)
    {
        if (_readGate is not null)
        {
            CheckReentrancy();
            T moved;
            lock (_readGate)
            {
                moved = Items[oldIndex];
                _readSnapshot = null;
                Items.RemoveAt(oldIndex);
                Items.Insert(newIndex, moved);
            }

            if (!_quiet)
            {
                ReportStorageChange(new(NotifyCollectionChangedAction.Move, moved, newIndex, oldIndex), countChanged: false);
                return;
            }

            _changedWhileQuiet = true;
            return;
        }

        if (!_quiet)
        {
            base.MoveItem(oldIndex, newIndex);
            return;
        }

        var item = Items[oldIndex];
        Items.RemoveAt(oldIndex);
        Items.Insert(newIndex, item);
        _changedWhileQuiet = true;
    }

    /// <inheritdoc/>
    protected override void ClearItems()
    {
        if (_readGate is not null)
        {
            CheckReentrancy();
            lock (_readGate)
            {
                Items.Clear();
                _readSnapshot = null;
            }

            if (!_quiet)
            {
                ReportStorageChange(ResetArgs, countChanged: true);
                return;
            }

            _changedWhileQuiet = true;
            return;
        }

        if (!_quiet)
        {
            base.ClearItems();
            return;
        }

        Items.Clear();
        _changedWhileQuiet = true;
    }

    /// <summary>Replaces the underlying items without raising events.</summary>
    /// <param name="items">The replacement items.</param>
    private void ReplaceStorage(List<T> items)
    {
        Items.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            Items.Add(items[i]);
        }
    }

    /// <summary>Publishes a storage mutation after releasing the read lock.</summary>
    /// <param name="args">The change event.</param>
    /// <param name="countChanged">Whether to report that the count changed.</param>
    private void ReportStorageChange(NotifyCollectionChangedEventArgs args, bool countChanged)
    {
        if (countChanged)
        {
            OnPropertyChanged(CountChangedArgs);
        }

        OnPropertyChanged(IndexerChangedArgs);
        OnCollectionChanged(args);
    }
}
