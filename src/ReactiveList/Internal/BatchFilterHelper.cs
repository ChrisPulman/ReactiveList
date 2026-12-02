// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides stateless batch and notification-stream filtering without per-item closure allocations.</summary>
internal static class BatchFilterHelper
{
    /// <summary>Filters a batch notification using explicit caller state and transfers batch ownership safely.</summary>
    /// <typeparam name="T">The non-nullable element type contained in the batch.</typeparam>
    /// <typeparam name="TState">The caller-supplied filter state type.</typeparam>
    /// <param name="notification">The source batch notification.</param>
    /// <param name="state">The state forwarded to <paramref name="predicate"/>.</param>
    /// <param name="predicate">Determines whether an item in the batch matches <paramref name="state"/>.</param>
    /// <returns>A filtered batch notification when at least one item matches; otherwise, <see langword="null"/>.</returns>
    internal static CacheNotify<T>? FilterBatch<T, TState>(
        CacheNotify<T> notification,
        TState state,
        Func<T, TState, bool> predicate)
        where T : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(notification);
        ArgumentExceptionHelper.ThrowIfNull(predicate);

        if (notification.Batch is null)
        {
            return null;
        }

        var sourceBatch = notification.Batch;
        var matchCount = 0;
        for (var i = 0; i < sourceBatch.Count; i++)
        {
            if (predicate(sourceBatch.Items[i], state))
            {
                matchCount++;
            }
        }

        if (matchCount == 0 && notification.Action != CacheAction.Reset)
        {
            return null;
        }

        var filteredItems = new T[matchCount];
        var writeIndex = 0;
        for (var i = 0; i < sourceBatch.Count; i++)
        {
            var item = sourceBatch.Items[i];
            if (!predicate(item, state))
            {
                continue;
            }

            filteredItems[writeIndex] = item;
            writeIndex++;
        }

        PooledBatch<T>? filteredBatch = new(filteredItems, filteredItems.Length, ReturnToPool: false);
        try
        {
            var action = BatchAction(notification.Action);
            var filteredNotification = new CacheNotify<T>(action, default, filteredBatch);
            filteredBatch = null;
            return filteredNotification;
        }
        finally
        {
            filteredBatch?.Dispose();
        }
    }

    /// <summary>Filters a cache notification stream using explicit caller state for both single-item and batch events.</summary>
    /// <typeparam name="T">The non-nullable element type carried by the stream.</typeparam>
    /// <typeparam name="TState">The caller-supplied filter state type.</typeparam>
    /// <param name="stream">The source cache notification stream.</param>
    /// <param name="state">The state forwarded to <paramref name="predicate"/>.</param>
    /// <param name="predicate">Determines whether an item matches <paramref name="state"/>.</param>
    /// <returns>An observable sequence containing only matching notifications and clear signals.</returns>
    internal static IObservable<CacheNotify<T>> FilterNotificationStream<T, TState>(
        IObservable<CacheNotify<T>> stream,
        TState state,
        Func<T, TState, bool> predicate)
        where T : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(stream);
        ArgumentExceptionHelper.ThrowIfNull(predicate);

        return stream
            .Map(notification => FilterNotification(notification, state, predicate))
            .Where(static notification => notification is not null)
            .Map(static notification => notification!);
    }

    /// <summary>Evaluates a single cache notification against <paramref name="predicate"/>.</summary>
    /// <typeparam name="T">The non-nullable element type carried by the notification.</typeparam>
    /// <typeparam name="TState">The caller-supplied filter state type.</typeparam>
    /// <param name="notification">The notification to filter.</param>
    /// <param name="state">The state forwarded to <paramref name="predicate"/>.</param>
    /// <param name="predicate">Determines whether an item matches <paramref name="state"/>.</param>
    /// <returns>The matching or narrowed notification, or <see langword="null"/> when nothing matches.</returns>
    internal static CacheNotify<T>? FilterNotification<T, TState>(
        CacheNotify<T> notification,
        TState state,
        Func<T, TState, bool> predicate)
        where T : notnull
    {
        ArgumentExceptionHelper.ThrowIfNull(notification);
        ArgumentExceptionHelper.ThrowIfNull(predicate);

        return notification.Action switch
        {
            CacheAction.Cleared => notification,
            CacheAction.Added or CacheAction.Removed
                when notification.Item is { } item && predicate(item, state) => notification,
            CacheAction.BatchAdded or CacheAction.BatchRemoved or CacheAction.BatchOperation or CacheAction.Reset
                when notification.Batch is not null => FilterBatch(notification, state, predicate),
            _ => null
        };
    }

    /// <summary>Gets the action to use for a narrowed batch.</summary>
    /// <param name="action">The original action.</param>
    /// <returns>The action of the filtered notification.</returns>
    private static CacheAction BatchAction(CacheAction action) =>
        action is CacheAction.BatchAdded or CacheAction.BatchRemoved or CacheAction.Reset ? action : CacheAction.BatchOperation;
}
