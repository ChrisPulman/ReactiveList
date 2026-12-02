// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how a merged sequence reacts to a source that is disposed, an observable factory that throws and changes that arrive during disposal.</summary>
public class LiveMergeSubscriptionTests
{
    /// <summary>A source that is already disposed completes the merged sequence at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SelectMany_SourceAlreadyDisposed_Completes()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]);
        source.Dispose();
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = source.Live.SelectMany(counter.Observe).Subscribe(recorder);

        await Assert.That(recorder.Completed).IsTrue();
        await Assert.That(counter.Subscribed).IsEqualTo(0);
    }

    /// <summary>A source that is disposed while the merge subscribes completes the merged sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SelectMany_SourceDisposedWhileSubscribing_Completes()
    {
        var source = new LiveQueryScriptedSource<LiveQueryRow>([new(0, 0, 0)]) { DisposeOnSubscribe = true };
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = source.Live.SelectMany(counter.Observe).Subscribe(recorder);

        await Assert.That(recorder.Completed).IsTrue();
    }

    /// <summary>An observable factory that throws ends the merged sequence with that failure.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SelectMany_FactoryThrows_ReportsTheFailure()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = list.Live.SelectMany(static _ => FailingFactory()).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Error is not null);
        await Assert.That(recorder.Error).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>A change that reaches the merge after it was disposed is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnTargetChanged_AfterDispose_IsIgnored()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        var subscription = (LiveMergeSubscription<LiveQueryRow, LiveQueryRow, int>)list.Live.SelectMany(counter.Observe).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == 1);
        subscription.Dispose();

        subscription.OnTargetChanged(null, new(NotifyCollectionChangedAction.Reset));

        await Assert.That(counter.Active).IsEqualTo(0);
        await Assert.That(counter.Subscribed).IsEqualTo(1);
    }

    /// <summary>A change that reaches the merge while another change is being applied is left to that change.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnTargetChanged_WhileAnotherChangeIsApplied_IsIgnored()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        var counter = new LiveQuerySubscriptionCounter();
        LiveMergeSubscription<LiveQueryRow, LiveQueryRow, int>? subscription = null;
        var nested = 0;
        var observable = list.Live.SelectMany(row => counter.ObserveWith(row, _ =>
        {
            // The selector runs while the outer change owns the mirror, so the nested change must be refused.
            subscription!.OnTargetChanged(null, new(NotifyCollectionChangedAction.Reset));
            nested++;
        }));
        subscription = (LiveMergeSubscription<LiveQueryRow, LiveQueryRow, int>)observable.Subscribe(new LiveQueryRecorder<int>());

        list.Add(new(1, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref nested) == 1);
        await Assert.That(counter.Active).IsEqualTo(1);
        subscription.Dispose();
        await Assert.That(counter.Active).IsEqualTo(0);
    }

    /// <summary>Creates an observable factory failure.</summary>
    /// <returns>Never returns.</returns>
    /// <exception cref="InvalidOperationException">Always thrown.</exception>
    private static IObservable<int> FailingFactory() => throw new InvalidOperationException("The factory failed.");
}
