// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Follows how many source items pass a test and reports a value derived from that count each time it changes. Without a test it
/// reads the source's own count. With one it keeps a running count from the notifications and copies the source only to start,
/// to confirm the start, and to repair a count that cannot be kept exactly. No item is retained.
/// </summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="TOut">The reported value type.</typeparam>
internal sealed class LiveTallySubscription<TRaw, TOut> : IDisposable
    where TRaw : notnull
{
    /// <summary>Guards the queue of retained notifications.</summary>
    private readonly Lock _gate = new();

    /// <summary>The retained notifications.</summary>
    private readonly Queue<PendingNotification<TRaw>> _pending = [];

    /// <summary>The subscription to the source stream.</summary>
    private readonly MultipleDisposable _disposables = [];

    /// <summary>The observer that receives the values.</summary>
    private readonly IObserver<TOut> _observer;

    /// <summary>The source.</summary>
    private readonly IReactiveSource<TRaw> _source;

    /// <summary>The test an item must pass to be counted, or <see langword="null"/> to count every item.</summary>
    private readonly Func<TRaw, bool>? _match;

    /// <summary>Derives the reported value from the count.</summary>
    private readonly Func<int, TOut> _project;

    /// <summary>Reads the reported value straight from the source, or <see langword="null"/> when items are counted.</summary>
    private readonly Func<TOut>? _read;

    /// <summary>Lets disposal wait for a pump on another thread and stops later pumps.</summary>
    private readonly DisposalGate _disposalGate = new();

    /// <summary>The number of signals not yet handled.</summary>
    private int _signals;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Non-zero once the source completed or failed.</summary>
    private int _completed;

    /// <summary>Non-zero once the observer was told the sequence ended.</summary>
    private int _terminated;

    /// <summary>The failure of the source, or <see langword="null"/>.</summary>
    private Exception? _error;

    /// <summary>Non-zero when a recount was requested.</summary>
    private int _resync;

    /// <summary>The current count of items that pass the test.</summary>
    private int _count;

    /// <summary>The number of source items implied by the notifications applied since the last copy.</summary>
    private int _sourceCount;

    /// <summary>The source revision when the stream was subscribed.</summary>
    private long _sequenceBase;

    /// <summary>The number of notifications received.</summary>
    private long _received;

    /// <summary>Notifications numbered up to this revision are already reflected in the last copy.</summary>
    private long _covered;

    /// <summary>Whether the last copy still has to be confirmed.</summary>
    private bool _settlePending;

    /// <summary>Whether a notification was applied since the last copy.</summary>
    private bool _appliedSinceCopy;

    /// <summary>Whether a value was reported.</summary>
    private bool _hasReported;

    /// <summary>The last reported value.</summary>
    private TOut? _last;

    /// <summary>Initializes a new instance of the <see cref="LiveTallySubscription{TRaw, TOut}"/> class.</summary>
    /// <param name="observer">The observer that receives the values.</param>
    /// <param name="source">The source.</param>
    /// <param name="match">The test an item must pass to be counted, or <see langword="null"/> to count every item.</param>
    /// <param name="project">Derives the reported value from the count.</param>
    /// <param name="read">Reads the reported value straight from the source, or <see langword="null"/> to count items that pass <paramref name="match"/>.</param>
    internal LiveTallySubscription(
        IObserver<TOut> observer,
        IReactiveSource<TRaw> source,
        Func<TRaw, bool>? match,
        Func<int, TOut> project,
        Func<TOut>? read)
    {
        _observer = observer;
        _source = source;
        _match = match;
        _project = project;
        _read = read;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _disposables.Dispose();
        _disposalGate.Close();
        lock (_gate)
        {
            while (_pending.Count > 0)
            {
                _pending.Dequeue().Notification.Batch?.Dispose();
            }
        }
    }

    /// <summary>Subscribes to the source and reports the first value.</summary>
    internal void Start()
    {
        // The first count must come from a copy of the source. A notification that arrives while the subscription is being made would
        // otherwise be applied to a count that has not been taken yet.
        Volatile.Write(ref _resync, 1);
        _sequenceBase = _source.Version;
        try
        {
            _disposables.Add(_source is IVersionedSnapshotSource<TRaw> versioned
                ? versioned.VersionedStream.Subscribe(OnVersionedNotification, OnError, OnCompleted)
                : _source.Stream.Subscribe(OnNotification, OnError, OnCompleted));
        }
        catch (ObjectDisposedException) when (_source.IsDisposed)
        {
            Volatile.Write(ref _completed, 1);
        }

        Signal();
    }

    /// <summary>Retains a notification and asks for a recount.</summary>
    /// <param name="notification">The notification.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnNotification(CacheNotify<TRaw> notification) => Enqueue(notification, null);

    /// <summary>Retains a notification with its source version and asks for a recount.</summary>
    /// <param name="versioned">The notification and its source version.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnVersionedNotification(VersionedNotification<TRaw> versioned) => Enqueue(versioned.Notification, versioned.Version);

    /// <summary>Retains a notification when the tally depends on its contents.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="knownVersion">The source version when supplied by the stream.</param>
    private void Enqueue(CacheNotify<TRaw> notification, long? knownVersion)
    {
        var accepted = false;
        if (_match is not null)
        {
            lock (_gate)
            {
                accepted = Volatile.Read(ref _disposed) == 0;
                if (accepted)
                {
                    _received++;
                    var version = knownVersion ?? (_source is IReactiveList<TRaw> ? _source.Version : _sequenceBase + _received);
                    _pending.Enqueue(new(notification, version));
                }
            }
        }

        if (!accepted)
        {
            notification.Batch?.Dispose();
        }

        Signal();
    }

    /// <summary>Records that the source failed.</summary>
    /// <param name="error">The failure.</param>
    private void OnError(Exception error)
    {
        _error = error;
        Volatile.Write(ref _completed, 1);
        Signal();
    }

    /// <summary>Records that the source completed.</summary>
    private void OnCompleted()
    {
        Volatile.Write(ref _completed, 1);
        Signal();
    }

    /// <summary>Handles signals one thread at a time, so values are reported in the order they were computed and outside any lock.</summary>
    private void Signal()
    {
        if (Interlocked.Increment(ref _signals) != 1)
        {
            return;
        }

        var observed = 1;
        while (true)
        {
            try
            {
                Pump();
            }
            catch (Exception ex)
            {
                Fail(ex);
                return;
            }

            var remaining = Interlocked.Add(ref _signals, -observed);
            if (remaining == 0)
            {
                return;
            }

            observed = remaining;
        }
    }

    /// <summary>Brings the count up to date, reports a changed value and ends the sequence when the source ended.</summary>
    private void Pump()
    {
        // Disposal closes the gate and waits for a pump on another thread, so nothing is reported after it returns.
        if (Volatile.Read(ref _disposed) != 0 || !_disposalGate.TryEnter())
        {
            return;
        }

        try
        {
            if (!_source.IsDisposed && TryReadValue(out var value))
            {
                Report(value);
            }

            if (Volatile.Read(ref _completed) != 0)
            {
                Terminate();
            }
        }
        finally
        {
            _disposalGate.Exit();
        }
    }

    /// <summary>Reads the current result unless the source shuts down during the read.</summary>
    /// <param name="value">The result of a successful read.</param>
    /// <returns>Whether a value was read.</returns>
    private bool TryReadValue([MaybeNullWhen(false)] out TOut value)
    {
        try
        {
            if (_read is not null)
            {
                value = _read();
            }
            else
            {
                Tally();
                value = _project(_count);
            }

            return true;
        }
        catch (ObjectDisposedException) when (_source.IsDisposed)
        {
            // Disposal can win after the initial check. The source stream still delivers its terminal signal.
            value = default;
            return false;
        }
    }

    /// <summary>Applies the retained notifications and recounts when the running count cannot be trusted.</summary>
    private void Tally()
    {
        do
        {
            var mustRecount = ApplyPending() || Volatile.Read(ref _resync) != 0;
            var settle = _settlePending && _appliedSinceCopy;
            var drift = _source is not IVersionedSnapshotSource<TRaw> && _sourceCount != _source.Count;
            if (mustRecount || drift || settle)
            {
                _ = Interlocked.Exchange(ref _resync, 0);
                Recount(settle && !mustRecount);
            }
        }
        while (Volatile.Read(ref _disposed) == 0 && HasPending());
    }

    /// <summary>Gets whether retained notifications remain.</summary>
    /// <returns><see langword="true"/> when more are waiting.</returns>
    private bool HasPending()
    {
        lock (_gate)
        {
            return _pending.Count > 0;
        }
    }

    /// <summary>Counts the items that pass the test in a consistent copy of the source.</summary>
    /// <param name="confirming">Whether this copy only confirms an earlier one.</param>
    private void Recount(bool confirming)
    {
        var (items, version) = ViewSourceRules.ReadVersioned(_source);
        var count = 0;
        for (var i = 0; i < items.Length; i++)
        {
            if (_match!(items[i]))
            {
                count++;
            }
        }

        _count = count;
        _sourceCount = items.Length;
        _covered = version;
        _appliedSinceCopy = false;
        _settlePending = !confirming && _source is not IVersionedSnapshotSource<TRaw>;
    }

    /// <summary>Applies every retained notification that the last copy does not already contain.</summary>
    /// <returns><see langword="true"/> when a notification could not be applied exactly.</returns>
    private bool ApplyPending()
    {
        var anomaly = false;
        while (Volatile.Read(ref _disposed) == 0 && TryTake(out var notification))
        {
            try
            {
                anomaly |= Apply(notification);
            }
            finally
            {
                notification.Batch?.Dispose();
            }

            _appliedSinceCopy = true;
        }

        return anomaly;
    }

    /// <summary>Takes the next retained notification that the last copy does not contain.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="true"/> when one was available.</returns>
    private bool TryTake(out CacheNotify<TRaw> notification)
    {
        while (true)
        {
            PendingNotification<TRaw> next;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    notification = null!;
                    return false;
                }

                next = _pending.Dequeue();
            }

            if (next.Version > _covered)
            {
                notification = next.Notification;
                return true;
            }

            next.Notification.Batch?.Dispose();
        }
    }

    /// <summary>Applies one notification to the running count.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="true"/> when the count must be rebuilt.</returns>
    private bool Apply(CacheNotify<TRaw> notification)
    {
        switch (notification.Action)
        {
            case CacheAction.Added:
                return Adjust(notification.Item, 1);
            case CacheAction.Removed:
                return Adjust(notification.Item, -1);
            case CacheAction.Updated:
            {
                // An item that replaces itself changed in place, so the test result it had before is not known and the count is rebuilt.
                if (notification.Item is not { } current || notification.Previous is not { } previous || ItemComparison.SameItem(previous, current))
                {
                    return true;
                }

                AdjustUpdate(previous, current);
                return false;
            }

            case CacheAction.Cleared:
            {
                _count = 0;
                _sourceCount = 0;
                return false;
            }

            case CacheAction.BatchAdded:
                return AdjustBatch(notification.Batch, 1);
            case CacheAction.BatchRemoved:
                return AdjustBatch(notification.Batch, -1);
            case CacheAction.Moved:
                return false;
            default:
                return true;
        }
    }

    /// <summary>Applies an item that joined or left the source.</summary>
    /// <param name="item">The item.</param>
    /// <param name="direction">1 when the item joined, -1 when it left.</param>
    /// <returns><see langword="true"/> when the count must be rebuilt.</returns>
    private bool Adjust(TRaw? item, int direction)
    {
        if (item is null)
        {
            return false;
        }

        _sourceCount += direction;
        if (_match!(item))
        {
            _count += direction;
        }

        return false;
    }

    /// <summary>Applies a replaced item.</summary>
    /// <param name="previous">The replaced item.</param>
    /// <param name="current">The replacement.</param>
    private void AdjustUpdate(TRaw previous, TRaw current)
    {
        if (_match!(previous))
        {
            _count--;
        }

        if (_match(current))
        {
            _count++;
        }
    }

    /// <summary>Applies a batch of items that joined or left the source.</summary>
    /// <param name="batch">The batch, or <see langword="null"/> when it carried none.</param>
    /// <param name="direction">1 when the items joined, -1 when they left.</param>
    /// <returns><see langword="true"/> when the count must be rebuilt.</returns>
    private bool AdjustBatch(PooledBatch<TRaw>? batch, int direction)
    {
        if (batch is null)
        {
            return true;
        }

        for (var i = 0; i < batch.Count; i++)
        {
            _ = Adjust(batch.Items[i], direction);
        }

        return false;
    }

    /// <summary>Reports the derived value when it differs from the last one reported.</summary>
    /// <param name="value">The value to report.</param>
    private void Report(TOut value)
    {
        if (_hasReported && EqualityComparer<TOut>.Default.Equals(_last!, value))
        {
            return;
        }

        _hasReported = true;
        _last = value;
        if (Volatile.Read(ref _disposed) == 0)
        {
            _observer.OnNext(value);
        }
    }

    /// <summary>Tells the observer the sequence ended and releases the subscription.</summary>
    private void Terminate()
    {
        if (Interlocked.Exchange(ref _terminated, 1) != 0)
        {
            return;
        }

        var error = _error;
        Dispose();
        if (error is not null)
        {
            _observer.OnError(error);
        }
        else
        {
            _observer.OnCompleted();
        }
    }

    /// <summary>Ends the sequence with an error raised by the test or the source.</summary>
    /// <param name="error">The failure.</param>
    private void Fail(Exception error)
    {
        _error = error;
        Terminate();
    }
}
