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
    /// <summary>The number of changed positions above which the contents are replaced with one reset notification.</summary>
    internal const int ResetThreshold = 32;

    /// <summary>The cached count change notification.</summary>
    private static readonly PropertyChangedEventArgs CountChangedArgs = new(nameof(Count));

    /// <summary>The cached indexer change notification.</summary>
    private static readonly PropertyChangedEventArgs IndexerChangedArgs = new("Item[]");

    /// <summary>The cached reset notification.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>Whether changes are applied without notifications until <see cref="EndBatch"/>.</summary>
    private bool _quiet;

    /// <summary>Whether a change was applied while quiet.</summary>
    private bool _changedWhileQuiet;

    /// <summary>Gets or sets the batch size above which a batch raises one reset instead of one notification per change.</summary>
    internal int ResetLimit { get; set; } = int.MaxValue;

    /// <summary>Starts applying one batch of changes, silently when the batch is larger than <see cref="ResetLimit"/>.</summary>
    /// <param name="size">The number of items in the batch.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BeginBatch(int size) => _quiet = size > ResetLimit;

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
        if (differences > ResetThreshold)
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
        Items.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            Items.Add(items[i]);
        }

        OnPropertyChanged(CountChangedArgs);
        OnPropertyChanged(IndexerChangedArgs);
        OnCollectionChanged(ResetArgs);
    }

    /// <inheritdoc/>
    protected override void InsertItem(int index, T item)
    {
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
        if (!_quiet)
        {
            base.ClearItems();
            return;
        }

        Items.Clear();
        _changedWhileQuiet = true;
    }
}
