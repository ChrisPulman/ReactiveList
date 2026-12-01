// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks windows whose bounds change over time: when a change is applied, and that a change touches only the items that enter or leave.</summary>
public class LiveQueryWindowTests
{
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
}
