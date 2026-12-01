// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies batch removals leave exactly the surviving items in a view, however many items leave.</summary>
public sealed class ViewBatchRemovalTests
{
    /// <summary>The number of items in the large removal.</summary>
    private const int Large = 100;

    /// <summary>The number of items mutated so the filter rejects them.</summary>
    private const int Mutated = 40;

    /// <summary>The distance between removed items in the positionless removal.</summary>
    private const int Stride = 2;

    /// <summary>The number of items in the positionless removal.</summary>
    private const int CountedItems = 400;

    /// <summary>The batch size above which the view replaces its contents with one reset.</summary>
    private const int SmallLimit = 20;

    /// <summary>The value that passes the filter.</summary>
    private const int Passing = 1;

    /// <summary>The value that fails the filter.</summary>
    private const int Failing = 100;

    /// <summary>The first value that fails the filter.</summary>
    private const int FilterLimit = 10;

    /// <summary>The values in a list with repeats.</summary>
    private static readonly int[] Repeats = [1, 2, 1, 3, 1, 4, 1];

    /// <summary>The values removed from a list with repeats.</summary>
    private static readonly int[] RemovedRepeats = [1, 1, 2];

    /// <summary>The values expected after removing the earliest repeats.</summary>
    private static readonly int[] KeptRepeats = [3, 1, 4, 1];

    /// <summary>Items the filter now rejects are still removed by a large range removal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveRange_LargeBatchWithItemsNoLongerMatching_EmptiesTheView()
    {
        using var list = new ReactiveList<MutableValue>();
        var items = new MutableValue[Large];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new(Passing);
        }

        list.AddRange(items);
        using var view = new ReactiveView<MutableValue>(list, static item => item.Value < FilterLimit, TimeSpan.Zero, Sequencer.Immediate);
        view.BatchResetLimit = SmallLimit;
        for (var i = 0; i < Mutated; i++)
        {
            items[i].Value = Failing;
        }

        list.RemoveRange(0, Large);

        await Assert.That(view.Items.Count).IsEqualTo(0);
    }

    /// <summary>A positionless batch removal finds its items without comparing each one with the mirror.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PositionlessBatchRemoval_ManyItems_FindsThemInOnePass()
    {
        var items = new EqualityCountingItem[CountedItems];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new(i);
        }

        using var source = new ReactiveList<EqualityCountingItem>(items);
        var buffer = new ViewChangeBuffer<EqualityCountingItem>(source);
        var sink = new RecordingMirrorSink<EqualityCountingItem>();

        // Every other item, newest first.
        var removed = new EqualityCountingItem[CountedItems / Stride];
        for (var i = 0; i < removed.Length; i++)
        {
            removed[i] = items[CountedItems - 1 - (i * Stride)];
        }

        var array = ArrayPool<EqualityCountingItem>.Shared.Rent(removed.Length);
        Array.Copy(removed, array, removed.Length);
        EqualityCountingItem.ResetComparisons();
        _ = buffer.Capture(new(CacheAction.BatchRemoved, null, new(array, removed.Length)), source.Version + 1);
        _ = buffer.ApplyNext(sink);

        await Assert.That(EqualityCountingItem.Comparisons).IsEqualTo(0);
        await Assert.That(sink.Events.Count).IsEqualTo(removed.Length);
        await Assert.That(buffer.Items.Count).IsEqualTo(CountedItems - removed.Length);
        for (var i = 0; i < buffer.Items.Count; i++)
        {
            await Assert.That(buffer.Items[i].Id % Stride).IsEqualTo(0);
        }
    }

    /// <summary>A large positionless removal removes the earliest equal items and keeps the rest in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveByValue_Duplicates_RemovesEarliestOccurrences()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(Repeats);
        using var filtered = new FilteredReactiveView<int>(list, static _ => true, Sequencer.Immediate, TimeSpan.Zero);
        using var sorted = new SortedReactiveView<int>(list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero);
        using var grouped = new GroupedReactiveView<int, int>(list, static value => value, Sequencer.Immediate, TimeSpan.Zero);

        list.Remove(RemovedRepeats.AsEnumerable());

        await Assert.That(filtered.Items).IsEquivalentTo(KeptRepeats, CollectionOrdering.Matching);
        await Assert.That(sorted.Items).IsEquivalentTo(ViewFuzzSupport.Sorted(KeptRepeats), CollectionOrdering.Matching);
        await Assert.That(grouped.Groups.Sum(static group => group.Items.Count)).IsEqualTo(KeptRepeats.Length);
    }
}
