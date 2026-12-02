// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that live queries follow a source that clears silently or whose user code throws during a change.</summary>
public class LiveQuerySourceFailureTests
{
    /// <summary>The first item name.</summary>
    private const string Alpha = "alpha";

    /// <summary>The second item name.</summary>
    private const string Beta = "beta";

    /// <summary>The third item name.</summary>
    private const string Gamma = "gamma";

    /// <summary>The name of the item that replaces the second one.</summary>
    private const string Replacement = "replacement";

    /// <summary>Every kind of live query still follows a list that is cleared without announcing the change to legacy observers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SilentClear_EmptiesEveryKindOfLiveQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0), new(1, 1, 1), new(TestData.TestValueTwo, 0, TestData.TestValueTwo)]);
        using var plain = list.Live.Where(static r => r.Tag == 0).ToView(Sequencer.Immediate, 0);
        using var ordered = list.Live.OrderBy(static r => r.Rank).Take(TestData.TestValueTwo).ToView(Sequencer.Immediate, 0);
        using var projected = list.Live.OrderBy(static r => r.Rank).Select(static r => r.Id).ToView(Sequencer.Immediate, 0);
        using var grouped = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
        var count = new LiveQueryRecorder<int>();
        var any = new LiveQueryRecorder<bool>();
        using var subscriptions = new MultipleDisposable { list.Live.Count().Subscribe(count), list.Live.Any().Subscribe(any) };
        await TestWaitHelpers.WaitUntilAsync(() => plain.Count == TestData.TestValueTwo && ordered.Count == TestData.TestValueTwo && grouped.Count == TestData.TestValueTwo);

        list.ClearWithoutDeallocation(notifyChange: false);

        await TestWaitHelpers.WaitUntilAsync(() => plain.Count == 0 && ordered.Count == 0 && projected.Count == 0 && grouped.Count == 0);
        await TestWaitHelpers.WaitUntilAsync(() => count.Last == 0 && !any.Last);
    }

    /// <summary>A silent clear on a source that still holds items is followed by later writes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SilentClear_ThenWrites_ViewsFollowTheNewContents()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0), new(1, 0, 1)]);
        using var view = list.Live.OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueTwo);

        list.ClearWithoutDeallocation(notifyChange: false);
        list.Add(new(TestData.TestValueFive, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual([TestData.TestValueFive]));
    }

    /// <summary>An edit whose equality throws is still committed, and live views and counts match the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EditWhoseEqualityThrows_ViewsMatchTheCommittedList()
    {
        var first = new ThrowingEqualityItem(Alpha);
        var second = new ThrowingEqualityItem(Beta);
        var third = new ThrowingEqualityItem(Gamma);
        var other = new ThrowingEqualityItem(Replacement);
        using var list = new ReactiveList<ThrowingEqualityItem>([first, second, third]);
        using var view = list.Live.OrderBy(static i => i.Name, StringComparer.Ordinal).ToView(Sequencer.Immediate, 0);
        var count = new LiveQueryRecorder<int>();
        using var subscription = list.Live.Count().Subscribe(count);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueThree);
        other.Failure.OnHash = true;

        Action edit = () => list.Edit(editor => editor[1] = other);

        await Assert.That(edit).Throws<InvalidOperationException>();
        string[] expected = [Alpha, Gamma, Replacement];
        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static i => i.Name).SequenceEqual(expected));
        await TestWaitHelpers.WaitUntilAsync(() => count.Last == TestData.TestValueThree);
    }

    /// <summary>A deferral whose release throws still announces the scope, and live views match the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeferralReleaseThatThrows_ViewsMatchTheCommittedList()
    {
        var first = new ThrowingEqualityItem(Alpha);
        var second = new ThrowingEqualityItem(Beta);
        var other = new ThrowingEqualityItem(Replacement);
        using var list = new ReactiveList<ThrowingEqualityItem>([first, second]);
        using var view = list.Live.ToView(Sequencer.Immediate, 0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueTwo);
        var deferral = list.DeferNotifications();
        list[1] = other;
        other.Failure.OnHash = true;

        Action release = deferral.Dispose;

        await Assert.That(release).Throws<InvalidOperationException>();
        string[] expected = [Alpha, Replacement];
        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static i => i.Name).SequenceEqual(expected));
    }
}
