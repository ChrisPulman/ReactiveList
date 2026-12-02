// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies <see cref="PendingNotificationQueue.TryDequeue{T}"/> against a queue that is missing, empty or filled.</summary>
public sealed class PendingNotificationQueueTests
{
    /// <summary>The revision of the first queued notification.</summary>
    private const long FirstVersion = 4;

    /// <summary>The revision of the second queued notification.</summary>
    private const long SecondVersion = 5;

    /// <summary>The count the caller read before the queue was emptied.</summary>
    private const int StaleCount = 3;

    /// <summary>Verifies a missing or empty queue yields nothing and leaves the published count alone.</summary>
    /// <param name="hasQueue">Whether the queue exists.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TryDequeue_MissingOrEmptyQueue_ReturnsFalse(bool hasQueue)
    {
        Queue<PendingNotification<int>>? queue = hasQueue ? new() : null;
        var count = StaleCount;

        var taken = PendingNotificationQueue.TryDequeue(queue, ref count, out var next);

        await Assert.That(taken).IsFalse();
        await Assert.That(next).IsEqualTo(default(PendingNotification<int>));
        await Assert.That(count).IsEqualTo(StaleCount);
    }

    /// <summary>Verifies the oldest notification is taken and the remaining count is published.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDequeue_FilledQueue_TakesTheOldestAndPublishesTheCount()
    {
        Queue<PendingNotification<int>> queue = new();
        queue.Enqueue(new(new(CacheAction.Added, 1), FirstVersion));
        queue.Enqueue(new(new(CacheAction.Added, 1), SecondVersion));
        var count = queue.Count;

        var taken = PendingNotificationQueue.TryDequeue(queue, ref count, out var next);

        await Assert.That(taken).IsTrue();
        await Assert.That(next.Version).IsEqualTo(FirstVersion);
        await Assert.That(count).IsEqualTo(1);
    }
}
