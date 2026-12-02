// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how views over an ordered list handle large inserts and window changes.</summary>
public class LiveListEngineTests
{
    /// <summary>The number of items that is too many to insert one by one.</summary>
    private const int Bulk = 40;

    /// <summary>The number of rows the window tests hold.</summary>
    private const int WindowRows = 10;

    /// <summary>A very large insert rebuilds the view from the source in one step.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task View_AfterAVeryLargeInsert_HoldsEveryItem()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        using var view = list.Live.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).ToView(Sequencer.Immediate, 0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == 1);

        list.AddRange(Enumerable.Range(1, Bulk).Select(static i => new LiveQueryRow(i, 0, 0)));

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == Bulk + 1);
        await Assert.That(view.Select(static r => r.Id)).IsEquivalentTo(Enumerable.Range(0, Bulk + 1), CollectionOrdering.Matching);
    }

    /// <summary>A window count that arrives while the view is being built is applied once the view starts.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task View_WindowCountArrivingWhileBuilding_IsApplied()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0), new(1, 0, 0), new(TestData.TestValueTwo, 0, 0)]);
        var take = new Signal<int>();

        // The condition runs while the view evaluates its items, which is after the window values were read.
        using var view = list.Live.Where(
            r =>
            {
                take.OnNext(1);
                return r.Id >= 0;
            }).Take(take).ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == 1);
    }

    /// <summary>A window that moves more items than the reset limit is rebuilt instead of slid.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task View_WindowMovingPastTheResetLimit_IsRebuilt()
    {
        using var list = new ReactiveList<LiveQueryRow>(Enumerable.Range(0, WindowRows).Select(static i => new LiveQueryRow(i, 0, i)));
        var skip = new Signal<int>();
        using var view = list.Live.OrderBy(static r => r.Rank).Skip(skip).Take(TestData.TestValueFive).ToView(Sequencer.Immediate, 0);
        skip.OnNext(0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueFive);
        view.BatchResetLimit = 1;

        skip.OnNext(TestData.TestValueTwo);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual(Enumerable.Range(TestData.TestValueTwo, TestData.TestValueFive)));
    }
}
