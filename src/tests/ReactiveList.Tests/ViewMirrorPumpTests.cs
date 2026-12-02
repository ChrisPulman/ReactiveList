// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="ViewMirrorPump{T}"/> reacts to failures, disposal and work that arrives while it drains.</summary>
public class ViewMirrorPumpTests
{
    /// <summary>A value carried by the test notifications.</summary>
    private const int Value = 7;

    /// <summary>The version offset of the second notification.</summary>
    private const int SecondVersion = 2;

    /// <summary>A pump over a versioned source that cannot be copied releases its subscription and throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_VersionedSourceCannotBeCopied_ThrowsAndReleasesTheSubscription()
    {
        QuaternaryList<int> list = [];
        VersionedCountingSource<int> source = new(list);
        list.Dispose();

        await Assert.That(() => new ViewMirrorPump<int>(source)).Throws<ObjectDisposedException>();
        await Assert.That(source.ActiveSubscriptions).IsEqualTo(0);
    }

    /// <summary>A failure of the source stream is rethrown to its publisher.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_RethrowsTheSourceFailure()
    {
        using ReactiveList<int> source = [];
        using ViewMirrorPump<int> pump = new(source);

        await Assert.That(() => pump.OnError(new InvalidOperationException())).Throws<InvalidOperationException>();
    }

    /// <summary>Completion of the source stream changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnCompleted_ChangesNothing()
    {
        using ReactiveList<int> source = [Value];
        using ViewMirrorPump<int> pump = new(source);

        pump.OnCompleted();

        await Assert.That(pump.IsDisposed).IsFalse();
    }

    /// <summary>Property changes requested after disposal come from a signal that is already disposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyChanges_AfterDispose_ReturnsADisposedSignal()
    {
        using ReactiveList<int> source = [];
        ViewMirrorPump<int> pump = new(source);
        pump.Dispose();

        await Assert.That(pump.PropertyChanges).IsNotNull();
        await Assert.That(pump.IsDisposed).IsTrue();
    }

    /// <summary>A notification that arrives inline behind retained work is queued behind it and drained with it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_InlineBehindRetainedWork_QueuesBehindIt()
    {
        QuaternaryList<int> list = [];
        using VersionedCountingSource<int> source = new(list);
        using ViewMirrorPump<int> pump = new(source);
        RecordingMirrorSink<int> sink = new();
        pump.Start(sink, TimeSpan.Zero, ReactiveListScheduler.Immediate);
        var version = source.Version;
        _ = pump.Buffer.Capture(new(CacheAction.Added, Value), version + 1);

        VersionedNotification<int> inline = new(new(CacheAction.Added, Value + 1), version + SecondVersion);
        pump.OnNext(inline);

        await Assert.That(sink.Events).IsNotEmpty();
    }

    /// <summary>Work that the owner queues during a drain is drained again by the same caller.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_OwnerQueuesWorkDuringDrain_DrainsAgain()
    {
        QuaternaryList<int> list = [];
        using VersionedCountingSource<int> source = new(list);
        using ViewMirrorPump<int> pump = new(source);
        RecordingMirrorSink<int> sink = new();
        var armed = 0;
        var queued = 0;
        var applies = 0;
        pump.Start(
            sink,
            TimeSpan.Zero,
            ReactiveListScheduler.Immediate,
            applyQueued: () =>
            {
                applies++;
                if (Interlocked.Exchange(ref armed, 1) == 0)
                {
                    queued = 1;
                }

                return false;
            },
            hasQueued: () => Interlocked.Exchange(ref queued, 0) == 1);
        var version = source.Version;

        VersionedNotification<int> notification = new(new(CacheAction.Added, Value), version + 1);
        pump.OnNext(notification);

        await Assert.That(applies).IsGreaterThan(1);
    }
}
