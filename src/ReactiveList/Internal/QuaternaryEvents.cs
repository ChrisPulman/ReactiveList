// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides the stateless notification queue, observer pipeline and legacy event helpers shared by the sharded collections.</summary>
/// <remarks>Notifications are queued while the shard lock is held and delivered by one background reader, so observers see changes in
/// the order they happened and never run under an internal lock.</remarks>
internal static class QuaternaryEvents
{
    /// <summary>Cached arguments reported for every legacy collection change.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetEventArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>Gets the cached observable of notifications, creating it on first use.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The notification observable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IObservable<CacheNotify<TItem>> GetStream<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull =>
        Volatile.Read(ref state.Stream) ?? CreateStream(state);

    /// <summary>Gets the cached observable of versioned notifications, creating it on first use.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The versioned notification observable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IObservable<VersionedNotification<TItem>> GetVersionedStream<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull =>
        Volatile.Read(ref state.VersionedStream) ?? CreateVersionedStream(state);

    /// <summary>Queues a notification for the background reader.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="notification">The notification to queue.</param>
    /// <param name="version">The collection version the change produced.</param>
    /// <param name="requiresSnapshot">Whether versioned observers must read a snapshot instead of applying the payload.</param>
    internal static void Enqueue<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        CacheNotify<TItem> notification,
        long version,
        bool requiresSnapshot = false)
        where TItem : notnull
    {
        var channel = Volatile.Read(ref state.EventChannel);
        _ = channel?.Writer.TryWrite(new(notification, version, requiresSnapshot));
    }

    /// <summary>Connects an observer to a pipeline and counts it as a subscriber.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <typeparam name="TPayload">The element type of the pipeline.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="observer">The observer to connect.</param>
    /// <param name="pipeline">The pipeline to subscribe to.</param>
    /// <returns>A handle that unsubscribes the observer.</returns>
    internal static QuaternarySubscription<TItem, TValue, TPayload> Attach<TItem, TValue, TPayload>(
        QuaternaryState<TItem, TValue> state,
        IObserver<TPayload> observer,
        IObservable<TPayload> pipeline)
        where TItem : notnull
    {
        var subscription = new QuaternarySubscription<TItem, TValue, TPayload>(state, observer);
        _ = Interlocked.Increment(ref state.SubscriberCount);
        try
        {
            subscription.Attach(pipeline.Subscribe(subscription));
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref state.Disposed) != 0)
        {
            subscription.OnCompleted();
        }
        catch
        {
            subscription.Dispose();
            throw;
        }

        return subscription;
    }

    /// <summary>Starts the event processor on first use.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns><see langword="true"/> when the processor is running; <see langword="false"/> when the collection is disposed.</returns>
    internal static bool EnsureEventProcessorStarted<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull =>
        Volatile.Read(ref state.EventProcessorStarted) != 0 || StartEventProcessor(state);

    /// <summary>Adds a collection-changed handler without losing concurrent additions.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="owner">The collection, which becomes the sender of the legacy events.</param>
    /// <param name="value">The handler to add.</param>
    internal static void AddCollectionChangedHandler<TItem, TValue>(QuaternaryState<TItem, TValue> state, object owner, NotifyCollectionChangedEventHandler? value)
        where TItem : notnull
    {
        // The processor can already be running when the collection is disposed, so the disposed flag is checked after starting it.
        if (value is null || !EnsureEventProcessorStarted(state) || Volatile.Read(ref state.Disposed) != 0)
        {
            return;
        }

        _ = Interlocked.CompareExchange(ref state.Owner, owner, null);
        var current = Volatile.Read(ref state.CollectionChanged);
        while (!TryCombine(ref state.CollectionChanged, ref current, value))
        {
            // Another thread changed the handler list first; try again against the list it left.
        }
    }

    /// <summary>Adds a handler to a handler list once, unless another thread changed the list since it was read.</summary>
    /// <param name="field">The handler list field.</param>
    /// <param name="current">The list as last read; replaced with the list now stored when the swap loses.</param>
    /// <param name="value">The handler to add.</param>
    /// <returns><see langword="true"/> when the handler was added; <see langword="false"/> when <paramref name="current"/> was stale.</returns>
    internal static bool TryCombine(ref NotifyCollectionChangedEventHandler? field, ref NotifyCollectionChangedEventHandler? current, NotifyCollectionChangedEventHandler? value)
    {
        var combined = (NotifyCollectionChangedEventHandler?)Delegate.Combine(current, value);
        var original = Interlocked.CompareExchange(ref field, combined, current);
        if (ReferenceEquals(original, current))
        {
            return true;
        }

        current = original;
        return false;
    }

    /// <summary>Removes a handler from a handler list once, unless another thread changed the list since it was read.</summary>
    /// <param name="field">The handler list field.</param>
    /// <param name="current">The list as last read; replaced with the list now stored when the swap loses.</param>
    /// <param name="value">The handler to remove.</param>
    /// <returns><see langword="true"/> when the handler was removed; <see langword="false"/> when <paramref name="current"/> was stale.</returns>
    internal static bool TryRemove(ref NotifyCollectionChangedEventHandler? field, ref NotifyCollectionChangedEventHandler? current, NotifyCollectionChangedEventHandler? value)
    {
        var remaining = (NotifyCollectionChangedEventHandler?)Delegate.Remove(current, value);
        var original = Interlocked.CompareExchange(ref field, remaining, current);
        if (ReferenceEquals(original, current))
        {
            return true;
        }

        current = original;
        return false;
    }

    /// <summary>Removes a collection-changed handler without losing concurrent changes.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="value">The handler to remove.</param>
    internal static void RemoveCollectionChangedHandler<TItem, TValue>(QuaternaryState<TItem, TValue> state, NotifyCollectionChangedEventHandler? value)
        where TItem : notnull
    {
        var current = Volatile.Read(ref state.CollectionChanged);
        while (current is not null && !TryRemove(ref state.CollectionChanged, ref current, value))
        {
            // Another thread changed the handler list first; try again against the list it left.
        }
    }

    /// <summary>Delivers one queued notification to the stream observers.</summary>
    /// <typeparam name="TPayload">The element type of the pipeline.</typeparam>
    /// <param name="pipeline">The signal feeding the observers.</param>
    /// <param name="notification">The notification to deliver.</param>
    internal static void DeliverToObservers<TPayload>(Signal<TPayload> pipeline, TPayload notification)
    {
        try
        {
            pipeline.OnNext(notification);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Observers are wrapped so they cannot throw here; this guards the pipeline itself.
        }
    }

    /// <summary>Creates and caches the notification observable.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The notification observable.</returns>
    private static QuaternaryStreamSource<TItem, TValue> CreateStream<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var created = new QuaternaryStreamSource<TItem, TValue>(state);
        return Interlocked.CompareExchange(ref state.Stream, created, null) ?? created;
    }

    /// <summary>Creates and caches the versioned notification observable.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The versioned notification observable.</returns>
    private static QuaternaryVersionedStreamSource<TItem, TValue> CreateVersionedStream<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var created = new QuaternaryVersionedStreamSource<TItem, TValue>(state);
        return Interlocked.CompareExchange(ref state.VersionedStream, created, null) ?? created;
    }

    /// <summary>Creates the channel and pipelines and starts the reader under the startup gate.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns><see langword="true"/> when the processor is running; <see langword="false"/> when the collection is disposed.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool StartEventProcessor<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var gate = Volatile.Read(ref state.EventGate);
        if (gate is null)
        {
            var created = new Lock();
            gate = Interlocked.CompareExchange(ref state.EventGate, created, null) ?? created;
        }

        lock (gate)
        {
            if (state.EventProcessorStarted != 0)
            {
                return true;
            }

            if (Volatile.Read(ref state.Disposed) != 0)
            {
                return false;
            }

            var channel = Channel.CreateUnbounded<QueuedNotification<TItem>>(
                new UnboundedChannelOptions { SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
            Signal<CacheNotify<TItem>> pipeline = new();
            Signal<VersionedNotification<TItem>> versionedPipeline = new();
            Volatile.Write(ref state.Pipeline, pipeline);
            Volatile.Write(ref state.VersionedPipeline, versionedPipeline);
            Volatile.Write(ref state.EventChannel, channel);
            _ = ProcessEventsAsync(state, channel, pipeline, versionedPipeline);

            // Disposal can complete before the channel is published. Once published, either side can close it.
            if (Volatile.Read(ref state.Disposed) != 0)
            {
                _ = channel.Writer.TryComplete();
                return false;
            }

            Volatile.Write(ref state.EventProcessorStarted, 1);
            return true;
        }
    }

    /// <summary>Reads queued notifications until the channel completes, then completes the pipelines.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="channel">The channel to drain.</param>
    /// <param name="pipeline">The signal feeding the observers.</param>
    /// <param name="versionedPipeline">The signal feeding the observers that also want each notification's version.</param>
    /// <returns>A task that completes when the collection is disposed and the queue is drained.</returns>
    private static async Task ProcessEventsAsync<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        Channel<QueuedNotification<TItem>> channel,
        Signal<CacheNotify<TItem>> pipeline,
        Signal<VersionedNotification<TItem>> versionedPipeline)
        where TItem : notnull
    {
        var reader = channel.Reader;
        while (await reader.WaitToReadAsync(CancellationToken.None).ConfigureAwait(false))
        {
            while (reader.TryRead(out var queued))
            {
                DeliverToObservers(pipeline, queued.Notification);

                // Keep the existing upsert payload on Stream. A versioned snapshot consumer cannot apply it as appends.
                var notification = queued.RequiresSnapshot ? new(CacheAction.BatchOperation, default) : queued.Notification;
                DeliverToObservers(versionedPipeline, new(notification, queued.Version));

                var handler = Volatile.Read(ref state.CollectionChanged);
                if (handler is not null)
                {
                    InvokeLegacyHandler(state, handler);
                }
            }
        }

        pipeline.OnCompleted();
        pipeline.Dispose();
        versionedPipeline.OnCompleted();
        versionedPipeline.Dispose();
    }

    /// <summary>Raises the CollectionChanged event using legacy INotifyCollectionChanged semantics.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="handler">The handlers to invoke.</param>
    /// <remarks>Every change is reported as a Reset because a sharded collection has no stable item index. The event is
    /// dispatched on the captured synchronization context if available, and a handler that throws does not stop later events.</remarks>
    private static void InvokeLegacyHandler<TItem, TValue>(QuaternaryState<TItem, TValue> state, NotifyCollectionChangedEventHandler handler)
        where TItem : notnull
    {
        var owner = Volatile.Read(ref state.Owner);
        if (state.SyncContext is null)
        {
            InvokeHandlerSafely(owner, handler);
            return;
        }

        state.SyncContext.Post(
            static dispatch =>
            {
                var target = (LegacyDispatch)dispatch!;
                InvokeHandlerSafely(target.Owner, target.Handler);
            },
            new LegacyDispatch(owner, handler));
    }

    /// <summary>Invokes a collection-changed handler and swallows its exceptions.</summary>
    /// <param name="owner">The collection raising the event.</param>
    /// <param name="handler">The handler to invoke.</param>
    private static void InvokeHandlerSafely(object? owner, NotifyCollectionChangedEventHandler handler)
    {
        try
        {
            handler(owner, ResetEventArgs);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A faulty handler must not stop later notifications.
        }
    }

    /// <summary>Carries a legacy handler invocation to the captured synchronization context.</summary>
    /// <param name="Owner">The collection raising the event.</param>
    /// <param name="Handler">The handlers to invoke.</param>
    private sealed record LegacyDispatch(object? Owner, NotifyCollectionChangedEventHandler Handler);
}
