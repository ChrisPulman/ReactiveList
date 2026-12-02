// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// The hand-off between the thread that delivers a list's notifications and the threads that commit changes while it does.
/// The state is <see cref="DrainingBit"/> while a thread delivers, plus <see cref="QueuedStep"/> for every change queued behind it.
/// </summary>
internal static class DrainState
{
    /// <summary>The state bit that is set while a thread delivers notifications.</summary>
    internal const int DrainingBit = 1;

    /// <summary>The amount a queued change adds to the state.</summary>
    internal const int QueuedStep = 2;

    /// <summary>Queues an item for the thread that is delivering; call with the publishing lock held.</summary>
    /// <typeparam name="TItem">The queued item type.</typeparam>
    /// <param name="drainState">The shared state.</param>
    /// <param name="pending">The queue, created on first use.</param>
    /// <param name="item">The item to queue.</param>
    /// <param name="observed">The state that was read last, which has <see cref="DrainingBit"/> set.</param>
    /// <returns><see langword="true"/> when the delivering thread released ownership first and the caller became the delivering thread.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool QueueBehind<TItem>(ref int drainState, ref Queue<TItem>? pending, in TItem item, int observed)
    {
        // The count goes up before the item is enqueued, so a delivering thread that fails to release ownership always finds it by taking the lock.
        var state = observed;
        while (true)
        {
            var seen = Interlocked.CompareExchange(ref drainState, state + QueuedStep, state);
            if (seen == state)
            {
                (pending ??= new()).Enqueue(item);
                return false;
            }

            if (seen == 0)
            {
                // The delivering thread released ownership between the read and the exchange, and nothing can claim it while the caller holds the lock.
                Volatile.Write(ref drainState, DrainingBit);
                return true;
            }

            state = seen;
        }
    }

    /// <summary>Takes the next queued item under the lock, or releases ownership when none is left.</summary>
    /// <typeparam name="TItem">The queued item type.</typeparam>
    /// <param name="drainState">The shared state.</param>
    /// <param name="pending">The queue, guarded by <paramref name="gate"/>; null until an item was queued.</param>
    /// <param name="gate">The publishing lock.</param>
    /// <param name="next">Receives the next item to deliver.</param>
    /// <returns><see langword="true"/> when the caller must deliver <paramref name="next"/>; <see langword="false"/> when ownership was released.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool TakeNext<TItem>(ref int drainState, ref Queue<TItem>? pending, Lock gate, out TItem? next)
    {
        do
        {
            // The queue is created by a publisher under the lock after it raised the count, so it is read only while holding the lock.
            lock (gate)
            {
                if (pending is { Count: > 0 })
                {
                    next = pending.Dequeue();
                    _ = Interlocked.Add(ref drainState, -QueuedStep);
                    return true;
                }
            }

            // Disposal can discard the queued items after the count was seen, so the release can succeed on a later attempt.
        }
        while (Interlocked.CompareExchange(ref drainState, 0, DrainingBit) != DrainingBit);

        next = default;
        return false;
    }
}
