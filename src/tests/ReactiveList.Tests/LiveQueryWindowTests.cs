// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks windows whose bounds change over time: when a change is applied, and that a change touches only the items that enter or leave.</summary>
public class LiveQueryWindowTests
{
    /// <summary>The number of rows the sources hold.</summary>
    private const int RowTotal = 100;

    /// <summary>The number of items a page exposes.</summary>
    private const int PageSize = TestData.TestValueTen;

    /// <summary>Sliding a window by one item over an ordered list removes the item that left and adds the item that entered, and nothing else.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_SlidingByOne_ChangesTwoItems()
    {
        using var list = new ReactiveList<LiveQueryRow>(CreateRows());
        var skip = new Signal<int>();
        using var view = list.Live.OrderBy(static r => r.Rank).Skip(skip).Take(PageSize).ToView(Sequencer.Immediate, 0);
        skip.OnNext(0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual(Enumerable.Range(0, PageSize)));
        var events = 0;
        view.CollectionChanged += (_, _) => Interlocked.Increment(ref events);

        skip.OnNext(1);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual(Enumerable.Range(1, PageSize)));
        await Assert.That(Volatile.Read(ref events)).IsEqualTo(TestData.TestValueTwo);
    }

    /// <summary>Sliding a window by half a page changes only the items that left and entered.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_SlidingByHalfAPage_ChangesOnlyTheDifference()
    {
        using var list = new ReactiveList<LiveQueryRow>(CreateRows());
        var skip = new Signal<int>();
        using var view = list.Live.OrderBy(static r => r.Rank).Skip(skip).Take(PageSize).ToView(Sequencer.Immediate, 0);
        skip.OnNext(0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == PageSize);
        var events = 0;
        view.CollectionChanged += (_, _) => Interlocked.Increment(ref events);

        skip.OnNext(PageSize / TestData.TestValueTwo);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual(Enumerable.Range(PageSize / TestData.TestValueTwo, PageSize)));
        await Assert.That(Volatile.Read(ref events)).IsEqualTo(PageSize);
    }

    /// <summary>Items that are inserted into the window while it is shown keep the window consistent with the sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_WindowSlidesAfterChanges_StayConsistent()
    {
        using var list = new ReactiveList<LiveQueryRow>(CreateRows());
        var skip = new Signal<int>();
        using var view = list.Live.OrderBy(static r => r.Rank).Skip(skip).Take(PageSize).ToView(Sequencer.Immediate, 0);
        skip.OnNext(TestData.TestValueFive);
        list.RemoveAt(TestData.TestValueSeven);
        list.Add(new(RowTotal, 0, 0));
        skip.OnNext(TestData.TestValueThree);
        skip.OnNext(PageSize * TestData.TestValueTwo);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual(Expected(list, PageSize * TestData.TestValueTwo)));
        skip.OnNext(TestData.TestValueFour);
        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual(Expected(list, TestData.TestValueFour)));
    }

    /// <summary>A window value that arrives while the view is still being created is applied without waiting for a source write.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WindowValue_ArrivingBeforeTheViewStarts_IsApplied()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0), new(1, 0, 1), new(TestData.TestValueTwo, 0, TestData.TestValueTwo)]);
        var take = new Signal<int>();
        var first = true;

        // The filter runs while the view is created, after the window was read and before the view listens for changes.
        using var view = list.Live.Where(r =>
        {
            if (first)
            {
                first = false;
                take.OnNext(TestData.TestValueTwo);
            }

            return r.Tag == 0;
        }).OrderBy(static r => r.Rank).Take(take).ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual([0, 1]));
    }

    /// <summary>Creates rows whose rank follows their identity.</summary>
    /// <returns>The rows.</returns>
    private static LiveQueryRow[] CreateRows()
    {
        var rows = new LiveQueryRow[RowTotal];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new(i, 0, i);
        }

        return rows;
    }

    /// <summary>Computes the identities a page of the list shows, ordered by rank and then identity.</summary>
    /// <param name="list">The list.</param>
    /// <param name="skip">The number of items the page skips.</param>
    /// <returns>The identities.</returns>
    private static int[] Expected(ReactiveList<LiveQueryRow> list, int skip) =>
        [.. list.ToArray().OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(skip).Take(PageSize).Select(static r => r.Id)];
}
