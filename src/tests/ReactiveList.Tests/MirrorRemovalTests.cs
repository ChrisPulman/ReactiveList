// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="MirrorRemoval"/> finds and removes batch items from a mirror.</summary>
public class MirrorRemovalTests
{
    /// <summary>The number of items removed by the compaction test.</summary>
    private const int Two = 2;

    /// <summary>Finding with repeat tracking reports an item that also occurs later in the mirror.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_TrackRepeats_ReportsRepeatedItem()
    {
        List<string> items = ["a", "b", "a"];
        using var batch = Batch("a");
        var removedAt = new int[1];

        var found = MirrorRemoval.Find(items, batch, trackRepeats: true, removedAt, out var repeated);

        await Assert.That(found).IsEqualTo(1);
        await Assert.That(removedAt[0]).IsEqualTo(0);
        await Assert.That(repeated).IsTrue();
    }

    /// <summary>Finding with repeat tracking reports no repeat when every found item is unique.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_TrackRepeats_UniqueItems_ReportsNoRepeat()
    {
        List<string> items = ["a", "b"];
        using var batch = Batch("b");
        var removedAt = new int[1];

        var found = MirrorRemoval.Find(items, batch, trackRepeats: true, removedAt, out var repeated);

        await Assert.That(found).IsEqualTo(1);
        await Assert.That(repeated).IsFalse();
    }

    /// <summary>Finding without repeat tracking stops once every batch item was found.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_WithoutTracking_StopsWhenBatchIsFound()
    {
        List<string> items = ["a", "a"];
        using var batch = Batch("a");
        var removedAt = new int[1];

        var found = MirrorRemoval.Find(items, batch, trackRepeats: false, removedAt, out var repeated);

        await Assert.That(found).IsEqualTo(1);
        await Assert.That(repeated).IsFalse();
    }

    /// <summary>Compacting removes the listed indices and returns the removed items in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compact_RemovesIndicesAndReturnsRemovedItems()
    {
        List<string> items = ["a", "b", "c"];
        int[] removedAt = [0, Two];

        var removed = MirrorRemoval.Compact(items, removedAt, Two);

        await Assert.That(removed).IsEquivalentTo(["a", "c"], CollectionOrdering.Matching);
        await Assert.That(items).IsEquivalentTo(["b"], CollectionOrdering.Matching);
    }

    /// <summary>Creates a one-item batch backed by a pooled array.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The batch, which returns its array when disposed.</returns>
    private static PooledBatch<string> Batch(string item)
    {
        var array = ArrayPool<string>.Shared.Rent(1);
        array[0] = item;
        return new(array, 1);
    }
}
