// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that <see cref="SerializedObserver{T}"/> serializes, orders and ends notifications.</summary>
public class SerializedObserverTests
{
    /// <summary>A second value sent while another is delivered.</summary>
    private const int Second = 2;

    /// <summary>A notification sent from inside a delivery is delivered after the current one, in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_FromInsideDelivery_IsQueuedBehindTheCurrentOne()
    {
        List<int> seen = [];
        SerializedObserver<int>? serialized = null;
        ActionObserver inner = new(
            value =>
            {
                seen.Add(value);
                if (value == 1)
                {
                    serialized!.OnNext(Second);
                    seen.Add(-1);
                }
            });
        serialized = new(inner);

        serialized.OnNext(1);

        await Assert.That(seen).IsEquivalentTo([1, -1, Second], CollectionOrdering.Matching);
    }

    /// <summary>Notifications after a terminal one or after a stop are ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Notifications_AfterTerminalOrStop_AreIgnored()
    {
        List<int> seen = [];
        var completed = 0;
        SerializedObserver<int> completing = new(new ActionObserver(seen.Add, onCompleted: () => completed++));
        completing.OnCompleted();
        completing.OnNext(1);
        completing.OnCompleted();

        SerializedObserver<int> stopped = new(new ActionObserver(seen.Add));
        stopped.Stop();
        stopped.OnNext(1);

        await Assert.That(completed).IsEqualTo(1);
        await Assert.That(seen).IsEmpty();
    }

    /// <summary>An error is delivered once and ends the sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnError_IsDeliveredOnce()
    {
        Exception? received = null;
        var errors = 0;
        SerializedObserver<int> serialized = new(new ActionObserver(static _ => { }, onError: error =>
        {
            received = error;
            errors++;
        }));
        InvalidOperationException failure = new();

        serialized.OnError(failure);
        serialized.OnError(failure);

        await Assert.That(received).IsSameReferenceAs(failure);
        await Assert.That(errors).IsEqualTo(1);
    }

    /// <summary>An observer that throws releases delivery so later notifications are still delivered.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OnNext_ObserverThrows_RethrowsAndKeepsDelivering()
    {
        List<int> seen = [];
        var fail = true;
        SerializedObserver<int> serialized = new(new ActionObserver(
            value =>
            {
                if (fail)
                {
                    throw new InvalidOperationException();
                }

                seen.Add(value);
            }));

        await Assert.That(() => serialized.OnNext(1)).Throws<InvalidOperationException>();
        fail = false;
        serialized.OnNext(Second);

        await Assert.That(seen).IsEquivalentTo([Second], CollectionOrdering.Matching);
    }

    /// <summary>An observer built from delegates.</summary>
    /// <param name="onNext">The value handler.</param>
    /// <param name="onError">The error handler.</param>
    /// <param name="onCompleted">The completion handler.</param>
    private sealed class ActionObserver(Action<int> onNext, Action<Exception>? onError = null, Action? onCompleted = null) : IObserver<int>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => onCompleted?.Invoke();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => onError?.Invoke(error);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(int value) => onNext(value);
    }
}
