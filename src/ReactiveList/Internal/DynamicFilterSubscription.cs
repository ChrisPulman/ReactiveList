// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Filters a notification stream with a predicate that changes over time. The stream is subscribed to once for the lifetime of the subscription, so a
/// predicate change never opens a gap in which notifications are lost; the newest predicate is simply read for each notification.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class DynamicFilterSubscription<T> : IDisposable
    where T : notnull
{
    /// <summary>The serialized downstream observer.</summary>
    private readonly SerializedObserver<CacheNotify<T>> _observer;

    /// <summary>The subscription to the stream; set after both subscriptions exist.</summary>
    private IDisposable? _streamSubscription;

    /// <summary>The subscription to the filter predicates.</summary>
    private IDisposable? _filterSubscription;

    /// <summary>The predicate applied to each notification; replaced as new predicates arrive.</summary>
    private Func<T, bool> _filter = static _ => true;

    /// <summary>Whether the subscription has been disposed or has ended; 1 once it has.</summary>
    private int _ended;

    /// <summary>Initializes a new instance of the <see cref="DynamicFilterSubscription{T}"/> class.</summary>
    /// <param name="observer">The downstream observer.</param>
    internal DynamicFilterSubscription(IObserver<CacheNotify<T>> observer) => _observer = new(observer);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) == 0)
        {
            _observer.Stop();
        }

        ReleaseSubscriptions();
    }

    /// <summary>Subscribes to the filter predicates and then to the stream.</summary>
    /// <param name="stream">The notification stream.</param>
    /// <param name="filters">The predicates; the newest one applies.</param>
    internal void Connect(IObservable<CacheNotify<T>> stream, IObservable<Func<T, bool>> filters)
    {
        // The predicates are subscribed first so a predicate that is emitted on subscription is in place before the first notification.
        Volatile.Write(ref _filterSubscription, filters.Subscribe(OnFilter, Fail, static () => { }));
        if (Volatile.Read(ref _ended) == 0)
        {
            Volatile.Write(ref _streamSubscription, stream.Subscribe(OnNotification, Fail, Complete));
        }

        // An error or disposal that raced with the subscribe calls above released nothing yet, so release now.
        if (Volatile.Read(ref _ended) != 0)
        {
            ReleaseSubscriptions();
        }
    }

    /// <summary>Ends the sequence with an error and releases both subscriptions.</summary>
    /// <param name="error">The error.</param>
    internal void Fail(Exception error)
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0)
        {
            return;
        }

        _observer.OnError(error);
        ReleaseSubscriptions();
    }

    /// <summary>Ends the sequence normally and releases both subscriptions.</summary>
    internal void Complete()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0)
        {
            return;
        }

        _observer.OnCompleted();
        ReleaseSubscriptions();
    }

    /// <summary>Stores the newest predicate.</summary>
    /// <param name="filter">The predicate.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnFilter(Func<T, bool> filter) => Volatile.Write(ref _filter, filter);

    /// <summary>Filters one notification and forwards it when it survives.</summary>
    /// <param name="notification">The notification.</param>
    private void OnNotification(CacheNotify<T> notification)
    {
        var forwarded = ReactiveListExtensions.FilterNotification(notification, Volatile.Read(ref _filter));
        if (forwarded is not null)
        {
            _observer.OnNext(forwarded);
        }
    }

    /// <summary>Disposes the stream and filter subscriptions, each at most once.</summary>
    private void ReleaseSubscriptions()
    {
        Interlocked.Exchange(ref _streamSubscription, null)?.Dispose();
        Interlocked.Exchange(ref _filterSubscription, null)?.Dispose();
    }
}
