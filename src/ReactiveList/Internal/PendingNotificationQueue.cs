// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Takes retained notifications from the queue a view keeps for them.</summary>
internal static class PendingNotificationQueue
{
    /// <summary>Takes the oldest notification and republishes the number that remain.</summary>
    /// <typeparam name="T">The source item type.</typeparam>
    /// <param name="pending">The queue, or <see langword="null"/> when nothing was ever retained.</param>
    /// <param name="pendingCount">The number of retained notifications, readable without the lock that guards the queue.</param>
    /// <param name="next">The oldest notification.</param>
    /// <returns><see langword="true"/> when a notification was taken; <see langword="false"/> when the queue was emptied after the caller last read the count.</returns>
    internal static bool TryDequeue<T>(Queue<PendingNotification<T>>? pending, ref int pendingCount, out PendingNotification<T> next)
    {
        if (pending is not { Count: > 0 })
        {
            next = default;
            return false;
        }

        next = pending.Dequeue();
        Volatile.Write(ref pendingCount, pending.Count);
        return true;
    }
}
