// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the grouping and projection layers that sit on top of a fused live query.</summary>
public class LiveFusedGroupCoreTests
{
    /// <summary>An added item fits when its position is within the held items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fits_Add_RequiresAPositionWithinTheHeldItems()
    {
        var item = new LiveQueryRow(0, 0, 0);

        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Add, item, 1), 1)).IsTrue();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Add, item, TestData.TestValueTwo), 1)).IsFalse();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Add, item, -1), 1)).IsFalse();
    }

    /// <summary>A removed item fits when its position holds an item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fits_Remove_RequiresAHeldPosition()
    {
        var item = new LiveQueryRow(0, 0, 0);

        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Remove, item, 0), 1)).IsTrue();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Remove, item, 1), 1)).IsFalse();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Remove, item, -1), 1)).IsFalse();
    }

    /// <summary>A replacement fits when it names one new item at a held position.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fits_Replace_RequiresOneItemAtAHeldPosition()
    {
        var item = new LiveQueryRow(0, 0, 0);
        var other = new LiveQueryRow(1, 0, 0);
        List<LiveQueryRow> two = [item, other];

        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Replace, item, other, 0), 1)).IsTrue();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Replace, item, other, 1), 1)).IsFalse();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Replace, two, two, 0), TestData.TestValueFive)).IsFalse();
    }

    /// <summary>A move fits when both positions hold items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fits_Move_RequiresBothPositionsToBeHeld()
    {
        var item = new LiveQueryRow(0, 0, 0);

        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Move, item, 1, 0), TestData.TestValueTwo)).IsTrue();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Move, item, TestData.TestValueTwo, 0), TestData.TestValueTwo)).IsFalse();
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Move, item, 0, TestData.TestValueTwo), TestData.TestValueTwo)).IsFalse();
    }

    /// <summary>Any other kind of change never fits, so the groups are rebuilt.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fits_Reset_NeverFits() =>
        await Assert.That(LiveGroupChanges.Fits(new(NotifyCollectionChangedAction.Reset), TestData.TestValueFive)).IsFalse();

    /// <summary>Rebuilding the groups of a disposed view changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Regroup_AfterDispose_ChangesNothing()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var core = (LiveFusedGroupCore<int, LiveQueryRow, LiveQueryRow>)list.Live.Feed.CreateGroups(
            static r => r.Tag,
            static r => r,
            null,
            Sequencer.Immediate,
            TimeSpan.Zero);
        core.Dispose();

        core.Regroup();

        await Assert.That(core.Count).IsEqualTo(1);
    }

    /// <summary>A projection over an unordered query follows moves of the source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProjectedView_OverAnUnorderedQuery_FollowsMoves()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(1, 0, 0), new(TestData.TestValueTwo, 0, 0), new(TestData.TestValueThree, 0, 0)]);
        LiveShape<LiveQueryRow> shape = new(null, LiveWindow.None);
        using var core = list.Live.Feed.CreateProjectedView(in shape, static r => r.Id, Sequencer.Immediate, TimeSpan.Zero);
        await TestWaitHelpers.WaitUntilAsync(() => core.Items.Count == TestData.TestValueThree);

        list.Move(0, TestData.TestValueTwo);

        await TestWaitHelpers.WaitUntilAsync(() => core.Items.SequenceEqual([TestData.TestValueTwo, TestData.TestValueThree, 1]));
    }
}
