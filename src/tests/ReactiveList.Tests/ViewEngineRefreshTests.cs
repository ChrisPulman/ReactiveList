// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how the sorted and filtered view engines react to refreshes and to filter changes that flip many items.</summary>
public class ViewEngineRefreshTests
{
    /// <summary>A rank that sorts last among the test items.</summary>
    private const int LastRank = 5;

    /// <summary>The rank of the middle test item.</summary>
    private const int MiddleRank = 2;

    /// <summary>The rank of the final test item.</summary>
    private const int HighestRank = 3;

    /// <summary>A refresh of an item the sorted engine does not hold inserts it in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Sorted_RefreshOfUnknownItem_InsertsItInOrder()
    {
        using ReactiveList<Ranked> source = [new(1), new(HighestRank)];
        using SortedViewEngine<Ranked> engine = new(source, new RankComparer());

        engine.ItemRefreshed(0, new(MiddleRank));

        await Assert.That(engine.Sorted.Count).IsEqualTo(HighestRank);
        await Assert.That(engine.Sorted[1].Rank).IsEqualTo(MiddleRank);
    }

    /// <summary>A refresh leaves an item in place while it stays in order and moves it when it does not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Sorted_RefreshOfKnownItem_StaysOrMovesWithItsRank()
    {
        Ranked first = new(1);
        using ReactiveList<Ranked> source = [first, new(MiddleRank), new(HighestRank)];
        using SortedViewEngine<Ranked> engine = new(source, new RankComparer());

        engine.ItemRefreshed(0, first);
        var stayed = ReferenceEquals(engine.Sorted[0], first);
        first.Rank = LastRank;
        engine.ItemRefreshed(0, first);

        await Assert.That(stayed).IsTrue();
        await Assert.That(ReferenceEquals(engine.Sorted[MiddleRank], first)).IsTrue();
    }

    /// <summary>Removing an item the sorted engine does not hold changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Sorted_RemovalOfUnknownItem_ChangesNothing()
    {
        using ReactiveList<Ranked> source = [new(1)];
        using SortedViewEngine<Ranked> engine = new(source, new RankComparer());

        engine.ItemRemoved(0, new(MiddleRank));

        await Assert.That(engine.Sorted.Count).IsEqualTo(1);
    }

    /// <summary>A refresh of an included item keeps it in the filtered projection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Filtered_RefreshOfIncludedItem_KeepsIt()
    {
        using ReactiveList<int> source = [1];
        using FilteredViewEngine<int> engine = new(source, static item => item > 0);

        engine.ItemRefreshed(0, 1);

        await Assert.That(engine.Filtered.Count).IsEqualTo(1);
    }

    /// <summary>A filter change that flips more items than the reset limit replaces the projection in one step.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Filtered_FilterFlipsMoreThanTheResetLimit_ReplacesTheProjection()
    {
        using ReactiveList<int> source = [1, MiddleRank, HighestRank];
        using FilteredViewEngine<int> engine = new(source, static item => item > 0) { Filtered = { ResetLimit = 0 } };
        engine.Start(TimeSpan.Zero, ReactiveListScheduler.Immediate);

        engine.SetFilter(static item => item > 1);
        engine.Refresh();

        await Assert.That(engine.Filtered.Count).IsEqualTo(MiddleRank);
    }

    /// <summary>Orders items by their rank.</summary>
    private sealed class RankComparer : IComparer<Ranked>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(Ranked? x, Ranked? y) => x!.Rank.CompareTo(y!.Rank);
    }

    /// <summary>An item whose rank can change.</summary>
    /// <param name="rank">The rank the item sorts by.</param>
    private sealed class Ranked(int rank)
    {
        /// <summary>Gets or sets the rank the item sorts by.</summary>
        public int Rank { get; set; } = rank;
    }
}
