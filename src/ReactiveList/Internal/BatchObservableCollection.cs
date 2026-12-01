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
    where T : notnull
{
    /// <summary>The number of changed positions above which the contents are replaced with one reset notification.</summary>
    internal const int ResetThreshold = 32;

    /// <summary>The cached count change notification.</summary>
    private static readonly PropertyChangedEventArgs CountChangedArgs = new(nameof(Count));

    /// <summary>The cached indexer change notification.</summary>
    private static readonly PropertyChangedEventArgs IndexerChangedArgs = new("Item[]");

    /// <summary>The cached reset notification.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>Edits the collection until it holds the target sequence, replacing it outright when many positions differ.</summary>
    /// <param name="target">The desired contents.</param>
    internal void ReconcileTo(List<T> target)
    {
        var differences = 0;
        var limit = Math.Min(target.Count, Count);
        for (var i = 0; i < limit; i++)
        {
            if (!ViewChangeBuffer<T>.SameItem(this[i], target[i]))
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
            if (!ViewChangeBuffer<T>.SameItem(this[i], target[i]))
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
}
