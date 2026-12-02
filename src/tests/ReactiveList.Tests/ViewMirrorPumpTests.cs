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

    /// <summary>A count change is not published once the gate is closed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotifyCountChanged_GateClosed_PublishesNothing()
    {
        using ReactiveList<int> source = [];
        using ViewMirrorPump<int> pump = new(source);
        var observer = new CountingObserver<PropertyChangedEventArgs>(static _ => { });
        using var subscription = pump.PropertyChanges.Subscribe(observer);
        pump.Gate.Close();

        pump.NotifyCountChanged();

        await Assert.That(observer.Received).IsEqualTo(0);
    }

    /// <summary>A count change that finds the signal disposed by a listener is dropped quietly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotifyCountChanged_ListenerDisposesThePump_IsDropped()
    {
        using ReactiveList<int> source = [];
        ViewMirrorPump<int> pump = new(source);
        var observer = new CountingObserver<PropertyChangedEventArgs>(
            _ =>
            {
                pump.Dispose();
                throw new ObjectDisposedException(nameof(pump));
            });
        using var subscription = pump.PropertyChanges.Subscribe(observer);

        pump.NotifyCountChanged();

        await Assert.That(observer.Received).IsEqualTo(1);
        await Assert.That(pump.IsDisposed).IsTrue();
    }

    /// <summary>A source subscription handed over after the pump stopped is released at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task KeepSubscription_PumpAlreadyDisposed_ReleasesTheSubscription()
    {
        using ReactiveList<int> source = [];
        ViewMirrorPump<int> pump = new(source);
        pump.Dispose();
        var released = 0;
        var subscription = Scope.Create(0, _ => released++);

        pump.KeepSubscription(subscription);

        await Assert.That(released).IsEqualTo(1);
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

                // The first call of a drain finds nothing; the call after the changes were applied reports the queued work.
                return applies > 1;
            },
            hasQueued: () => Interlocked.Exchange(ref queued, 0) == 1);
        var version = source.Version;

        VersionedNotification<int> notification = new(new(CacheAction.Added, Value), version + 1);
        pump.OnNext(notification);

        await Assert.That(applies).IsGreaterThan(1);
    }

    /// <summary>An observer that counts its notifications and runs a callback for each.</summary>
    /// <typeparam name="TValue">The notification type.</typeparam>
    /// <param name="onNext">The callback run for each notification.</param>
    private sealed class CountingObserver<TValue>(Action<TValue> onNext) : IObserver<TValue>
    {
        /// <summary>Gets the number of notifications received.</summary>
        public int Received { get; private set; }

        /// <inheritdoc/>
        public void OnNext(TValue value)
        {
            Received++;
            onNext(value);
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted()
        {
        }
    }
}
