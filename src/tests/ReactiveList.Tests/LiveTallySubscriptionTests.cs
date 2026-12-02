// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how counts and presence checks react to a source that fails, completes, is disposed or sends unusual notifications.</summary>
public class LiveTallySubscriptionTests
{
    /// <summary>A source that is disposed while the count subscribes completes the count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_SourceDisposedWhileSubscribing_Completes()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]) { DisposeOnSubscribe = true };
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = source.Live.Count(static r => r.Tag == 0).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Completed);
    }

    /// <summary>A source that fails ends the count with that failure.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_SourceFails_ReportsTheFailure()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]);
        var recorder = new LiveQueryRecorder<int>();
        var failure = new InvalidOperationException("The source failed.");
        using var subscription = source.Live.Count(static r => r.Tag == 0).Subscribe(recorder);

        source.Fail(failure);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Error is not null);
        await Assert.That(recorder.Error).IsEqualTo(failure);
        await Assert.That(recorder.Values).IsEquivalentTo([1], CollectionOrdering.Matching);
    }

    /// <summary>A condition that throws ends the count with that failure.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_ConditionThrows_ReportsTheFailure()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]);
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = source.Live.Count(static _ => throw new InvalidOperationException("The condition failed.")).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Error is not null);
        await Assert.That(recorder.Error).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>An observer that throws while the count completes does not break the subscription, and is told once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_ObserverThrowsOnCompletion_IsToldOnce()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]);
        var completions = 0;
        var observer = new LiveQueryActionObserver<int>(
            static _ => { },
            () =>
            {
                _ = Interlocked.Increment(ref completions);
                throw new InvalidOperationException("The observer failed.");
            });
        using var subscription = source.Live.Count(static r => r.Tag == 0).Subscribe(observer);

        source.Complete();

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref completions) > 0);
        await Assert.That(Volatile.Read(ref completions)).IsEqualTo(1);
    }

    /// <summary>A change made while a value is being delivered is counted once delivery returns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_ChangeDuringDelivery_IsCountedAfterwards()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]);
        var recorder = new LiveQueryRecorder<int>();
        var added = 0;
        var observer = new LiveQueryActionObserver<int>(
            value =>
            {
                recorder.OnNext(value);
                if (Interlocked.Exchange(ref added, 1) == 0)
                {
                    source.Add(new(1, 0, 0));
                }
            },
            static () => { });

        using var subscription = source.Live.Count(static r => r.Tag == 0).Subscribe(observer);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == TestData.TestValueTwo);
        await Assert.That(recorder.Values).IsEquivalentTo([1, TestData.TestValueTwo], CollectionOrdering.Matching);
    }

    /// <summary>Notifications that do not describe the change exactly make the count read the source again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_UnusualNotifications_RecountTheSource()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]);
        var recorder = new LiveQueryRecorder<int>();
        using var subscription = source.Live.Count(static r => r.Tag == 0).Subscribe(recorder);
        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == 1);

        source.AddWithoutNotification(new(1, 0, 0));
        source.Emit(new(CacheAction.Added, null));
        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == TestData.TestValueTwo);

        var third = new LiveQueryRow(TestData.TestValueTwo, 0, 0);
        source.AddWithoutNotification(third);
        source.Emit(new(CacheAction.Updated, third));
        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == TestData.TestValueThree);

        source.AddWithoutNotification(new(TestData.TestValueThree, 0, 0));
        source.Emit(new(CacheAction.BatchAdded, null));
        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == TestData.TestValueFour);
    }

    /// <summary>An item that replaces itself after changing in place makes the count read the source again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_ItemReplacingItself_RecountsTheSource()
    {
        var row = new LiveQueryRow(0, 0, 0);
        var source = new LiveQueryScriptedSource<LiveQueryRow>([row]);
        var recorder = new LiveQueryRecorder<int>();
        using var subscription = source.Live.Count(static r => r.Tag == 0).Subscribe(recorder);
        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == 1);

        row.Change(1, 0);
        source.Emit(new(CacheAction.Updated, row, Previous: row));

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Last == 0);
    }
}
