// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>An observable collection that applies range changes with a single reset notification.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class RangeObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>The cached property-change arguments for count updates.</summary>
    private static readonly PropertyChangedEventArgs CountChangedEventArgs = new(nameof(Count));

    /// <summary>The cached property-change arguments for indexed item updates.</summary>
    private static readonly PropertyChangedEventArgs ItemArrayChangedEventArgs = new("Item[]");

    /// <summary>The cached collection-reset event arguments.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetEventArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>Initializes a new instance of the <see cref="RangeObservableCollection{T}"/> class.</summary>
    public RangeObservableCollection()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RangeObservableCollection{T}"/> class with a copy of <paramref name="items"/>.</summary>
    /// <param name="items">The initial items.</param>
    public RangeObservableCollection(List<T> items)
        : base(new List<T>(items))
    {
    }

    /// <summary>Gets or sets the list sequence number of the last change applied; changes at or below it are skipped.</summary>
    public long AppliedSequence { get; set; }

    /// <summary>Inserts items at an index and raises one reset.</summary>
    /// <param name="index">The insertion index.</param>
    /// <param name="items">The items to insert.</param>
    internal void InsertRange(int index, T[] items)
    {
        if (items.Length == 0)
        {
            return;
        }

        CheckReentrancy();
        EnsureCapacity(Items.Count + items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            Items.Insert(index + i, items[i]);
        }

        RaiseReset();
    }

    /// <summary>Replaces the contents and raises one reset, unless both the old and new contents are empty.</summary>
    /// <param name="items">The new contents.</param>
    internal void ReplaceAll(T[] items)
    {
        if (items.Length == 0 && Items.Count == 0)
        {
            return;
        }

        CheckReentrancy();
        Items.Clear();
        EnsureCapacity(items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            Items.Add(items[i]);
        }

        RaiseReset();
    }

    /// <summary>Empties the collection and raises a reset when it held items.</summary>
    internal void ClearIfNotEmpty()
    {
        if (Items.Count == 0)
        {
            return;
        }

        CheckReentrancy();
        Items.Clear();
        RaiseReset();
    }

    /// <summary>Removes a contiguous range and raises one reset.</summary>
    /// <param name="index">The first index to remove.</param>
    /// <param name="count">The number of items to remove.</param>
    internal void RemoveRange(int index, int count)
    {
        if (count == 0)
        {
            return;
        }

        CheckReentrancy();
        if (Items is List<T> list)
        {
            list.RemoveRange(index, count);
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                Items.RemoveAt(index);
            }
        }

        RaiseReset();
    }

    /// <summary>Raises the count, indexer and reset notifications.</summary>
    private void RaiseReset()
    {
        OnPropertyChanged(CountChangedEventArgs);
        OnPropertyChanged(ItemArrayChangedEventArgs);
        OnCollectionChanged(ResetEventArgs);
    }

    /// <summary>Grows the backing list so adding items does not reallocate repeatedly.</summary>
    /// <param name="capacity">The required capacity.</param>
    private void EnsureCapacity(int capacity)
    {
        if (Items is not List<T> list || list.Capacity >= capacity)
        {
            return;
        }

        list.Capacity = capacity;
    }
}
