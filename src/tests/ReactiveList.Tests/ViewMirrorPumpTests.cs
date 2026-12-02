// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies the start, drain and disposal edges of <see cref="ViewMirrorPump{T}"/>.</summary>
public sealed class ViewMirrorPumpTests
{
    /// <summary>The first value inserted.</summary>
    private const int FirstItem = 7;

    /// <summary>The second value inserted.</summary>
    private const int SecondItem = 8;

    /// <summary>The source revision of the second notification.</summary>
    private const long SecondVersion = 2;

    /// <summary>The call of the work check that reports queued work once.</summary>
    private const int QueuedWorkCall = 3;

    /// <summary>The event the recording sink writes when the mirror is rebuilt.</summary>
    private const string ResetEvent = "reset";

    /// <summary>Verifies a failed first copy releases the source subscription and rethrows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_CopyFails_ReleasesTheSubscription()
    {
        using var inner = new QuaternaryList<int>();
        using var source = new VersionedCountingSource<int>(inner) { FailCopies = true };

        await Assert.That(() => new ViewMirrorPump<int>(source)).Throws<InvalidOperationException>();

        await Assert.That(source.ActiveSubscriptions).IsEqualTo(0);
    }

    /// <summary>Verifies a failure reported by the source is rethrown and completion is accepted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_SourceFails_Rethrows()
    {
        using var source = new ScriptedViewSource<int>();
        using var pump = new ViewMirrorPump<int>(source);

        pump.OnCompleted();

        await Assert.That(() => pump.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();
    }

    /// <summary>Verifies a notification that arrives while earlier ones are retained is queued behind them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_NotificationsAlreadyRetained_AppliesInOrder()
    {
        using var inner = new QuaternaryList<int>();
        using var source = new VersionedCountingSource<int>(inner);
        using var pump = new ViewMirrorPump<int>(source);
        var sink = new RecordingMirrorSink<int>();
        pump.Start(sink, TimeSpan.Zero, ReactiveListScheduler.Immediate);
        _ = pump.Buffer.Capture(new(CacheAction.Added, FirstItem, CurrentIndex: 0), 1);

        pump.OnNext(new VersionedNotification<int>(new(CacheAction.Added, SecondItem, CurrentIndex: 1), SecondVersion));

        await Assert.That(sink.Events).IsEquivalentTo(["insert:0:1", "insert:1:1"]);
        await Assert.That(pump.Buffer.Items).IsEquivalentTo([FirstItem, SecondItem], CollectionOrdering.Matching);
    }

    /// <summary>Verifies work that arrives while an inline drain finishes is drained before the call returns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_WorkArrivesDuringInlineDrain_DrainsAgain()
    {
        using var inner = new QuaternaryList<int>();
        using var source = new VersionedCountingSource<int>(inner);
        using var pump = new ViewMirrorPump<int>(source);
        var sink = new RecordingMirrorSink<int>();
        var checks = 0;
        pump.Start(
            sink,
            TimeSpan.Zero,
            ReactiveListScheduler.Immediate,
            hasQueued: () =>
            {
                checks++;
                return checks == QueuedWorkCall;
            });

        pump.OnNext(new VersionedNotification<int>(new(CacheAction.Added, FirstItem, CurrentIndex: 0), 1));

        await Assert.That(sink.Events).IsEquivalentTo(["insert:0:1"]);
        await Assert.That(checks).IsGreaterThan(QueuedWorkCall);
    }

    /// <summary>Verifies work queued by the owner both before and after the changes is applied and reported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Refresh_OwnerWorkQueued_RebuildsTheMirror()
    {
        using var source = new ScriptedViewSource<int>();
        using var pump = new ViewMirrorPump<int>(source);
        var sink = new RecordingMirrorSink<int>();
        pump.Start(sink, TimeSpan.Zero, ReactiveListScheduler.Immediate, static () => true);

        pump.Refresh();

        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
    }

    /// <summary>Verifies a drain requested while another drain owns the pump is left to that drain.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Drain_WhileAnotherDrainOwnsThePump_ReturnsAtOnce()
    {
        using var source = new ScriptedViewSource<int>();
        using var pump = new ViewMirrorPump<int>(source);
        var sink = new RecordingMirrorSink<int>();
        var nestedDrains = 0;
        sink.OnReset = () =>
        {
            pump.Drain();
            nestedDrains++;
        };
        pump.Start(sink, TimeSpan.Zero, ReactiveListScheduler.Immediate);

        pump.Refresh();

        await Assert.That(nestedDrains).IsEqualTo(1);
        await Assert.That(sink.Events).IsEquivalentTo([ResetEvent]);
    }

    /// <summary>Verifies a drain before the pump started has nothing to apply.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Drain_BeforeStart_DoesNothing()
    {
        using var source = new ScriptedViewSource<int>();
        using var pump = new ViewMirrorPump<int>(source);

        pump.Drain();

        await Assert.That(pump.IsDisposed).IsFalse();
    }

    /// <summary>Verifies a pump disposed before it started releases the source subscription at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Start_AfterDispose_ReleasesTheSourceSubscription()
    {
        using var source = new ScriptedViewSource<int>();
        var pump = new ViewMirrorPump<int>(source);
        pump.Dispose();

        pump.Start(new RecordingMirrorSink<int>(), TimeSpan.Zero, ReactiveListScheduler.Immediate);

        await Assert.That(source.Notifications.HasObserver).IsFalse();
    }

    /// <summary>Verifies the property change stream of a disposed pump is already disposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyChanges_AfterDispose_ReturnsADisposedSignal()
    {
        using var source = new ScriptedViewSource<int>();
        var pump = new ViewMirrorPump<int>(source);
        pump.Dispose();

        await Assert.That(() => pump.PropertyChanges.Subscribe(static _ => { })).Throws<ObjectDisposedException>();
    }
}
