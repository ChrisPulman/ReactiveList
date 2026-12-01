// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Forwards notifications from several threads to one observer so the observer sees a serialized sequence. Notifications queue while another thread is
/// delivering, are delivered outside any lock, and stop after the first terminal notification or after <see cref="Stop"/>.
/// </summary>
/// <typeparam name="T">The notification value type.</typeparam>
/// <param name="observer">The observer that receives the serialized notifications.</param>
internal sealed class SerializedObserver<T>(IObserver<T> observer) : IObserver<T>
{
    /// <summary>Guards the queue and the flags.</summary>
    private readonly Lock _gate = new();

    /// <summary>The notifications waiting for the delivering thread.</summary>
    private readonly Queue<Pending> _pending = [];

    /// <summary>Whether a thread is currently delivering.</summary>
    private bool _delivering;

    /// <summary>Whether a terminal notification was queued or the observer was stopped.</summary>
    private bool _done;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(T value) => Enqueue(new(value, null, false), terminal: false);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => Enqueue(new(default, error, false), terminal: true);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => Enqueue(new(default, null, true), terminal: true);

    /// <summary>Drops queued notifications and ignores later ones.</summary>
    internal void Stop()
    {
        lock (_gate)
        {
            _done = true;
            _pending.Clear();
        }
    }

    /// <summary>Queues a notification and delivers when no other thread is.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="terminal">Whether it ends the sequence.</param>
    private void Enqueue(in Pending notification, bool terminal)
    {
        lock (_gate)
        {
            if (_done)
            {
                return;
            }

            _done = terminal;
            _pending.Enqueue(notification);
            if (_delivering)
            {
                return;
            }

            _delivering = true;
        }

        Drain();
    }

    /// <summary>Delivers queued notifications until none remain; the delivery flag is released even when the observer throws.</summary>
    private void Drain()
    {
        while (true)
        {
            Pending next;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    _delivering = false;
                    return;
                }

                next = _pending.Dequeue();
            }

            try
            {
                Deliver(in next);
            }
            catch
            {
                lock (_gate)
                {
                    _delivering = false;
                }

                throw;
            }
        }
    }

    /// <summary>Sends one notification to the observer.</summary>
    /// <param name="notification">The notification.</param>
    private void Deliver(in Pending notification)
    {
        if (notification.Error is not null)
        {
            observer.OnError(notification.Error);
        }
        else if (notification.Completed)
        {
            observer.OnCompleted();
        }
        else
        {
            observer.OnNext(notification.Value!);
        }
    }

    /// <summary>A notification waiting to be delivered.</summary>
    /// <param name="Value">The value of a value notification.</param>
    /// <param name="Error">The error of an error notification.</param>
    /// <param name="Completed">Whether this is the completion notification.</param>
    private readonly record struct Pending(T? Value, Exception? Error, bool Completed);
}
