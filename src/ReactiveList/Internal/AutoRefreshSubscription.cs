// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Watches <see cref="INotifyPropertyChanged.PropertyChanged"/> on every item that a change-set stream currently holds and emits a refresh for each
/// relevant property change. A handler is attached when an item is added or swapped in and detached as soon as the item is removed, replaced or cleared,
/// when the source ends, or when the subscription is disposed.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class AutoRefreshSubscription<T> : IObserver<ChangeSet<T>>, IDisposable
    where T : INotifyPropertyChanged
{
    /// <summary>The property to watch, or <see langword="null"/> or empty to watch every property.</summary>
    private readonly string? _propertyName;

    /// <summary>The downstream observer; only called by the thread that owns delivery.</summary>
    private readonly IObserver<ChangeSet<T>> _observer;

    /// <summary>Guards the watch table, the pending queue and the lifecycle flags.</summary>
    private readonly Lock _gate = new();

    /// <summary>The watched items, compared by reference, so equal but distinct items are watched separately.</summary>
    private readonly Dictionary<object, Watch> _watches = [with(ReferenceComparer.Instance)];

    /// <summary>The notifications waiting for the delivering thread.</summary>
    private readonly Queue<Pending> _pending = [];

    /// <summary>The subscription to the source.</summary>
    private IDisposable? _sourceSubscription;

    /// <summary>Whether a thread is currently delivering notifications.</summary>
    private bool _delivering;

    /// <summary>Whether the subscription ended through disposal, completion or error.</summary>
    private bool _finished;

    /// <summary>Initializes a new instance of the <see cref="AutoRefreshSubscription{T}"/> class.</summary>
    /// <param name="observer">The downstream observer.</param>
    /// <param name="propertyName">The property to watch, or <see langword="null"/> or empty to watch every property.</param>
    internal AutoRefreshSubscription(IObserver<ChangeSet<T>> observer, string? propertyName)
    {
        _observer = observer;
        _propertyName = propertyName;
    }

    /// <inheritdoc/>
    public void OnNext(ChangeSet<T> value)
    {
        lock (_gate)
        {
            if (_finished)
            {
                return;
            }

            ApplyChanges(value);
            _pending.Enqueue(new(value, null, false));
        }

        Drain();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => Finish(new(default, error, false));

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => Finish(new(default, null, true));

    /// <inheritdoc/>
    public void Dispose()
    {
        IDisposable? sourceSubscription;
        List<Watch> detached;
        lock (_gate)
        {
            if (_finished)
            {
                return;
            }

            _finished = true;
            _pending.Clear();
            sourceSubscription = _sourceSubscription;
            _sourceSubscription = null;
            detached = TakeAllWatches();
        }

        Detach(detached);
        sourceSubscription?.Dispose();
    }

    /// <summary>Connects the subscription to its source.</summary>
    /// <param name="source">The change-set stream.</param>
    internal void Connect(IObservable<ChangeSet<T>> source)
    {
        var subscription = source.Subscribe(this);
        bool finished;
        lock (_gate)
        {
            finished = _finished;
            if (!finished)
            {
                _sourceSubscription = subscription;
            }
        }

        if (finished)
        {
            subscription.Dispose();
        }
    }

    /// <summary>Detaches the handlers of several watches.</summary>
    /// <param name="watches">The watches.</param>
    private static void Detach(List<Watch> watches)
    {
        for (var i = 0; i < watches.Count; i++)
        {
            Detach(watches[i]);
        }
    }

    /// <summary>Detaches the handler of one watch.</summary>
    /// <param name="watch">The watch.</param>
    private static void Detach(Watch watch) => watch.Item.PropertyChanged -= watch.Handler;

    /// <summary>Ends the subscription with a terminal notification and detaches every handler.</summary>
    /// <param name="terminal">The terminal notification.</param>
    private void Finish(in Pending terminal)
    {
        IDisposable? sourceSubscription;
        List<Watch> detached;
        lock (_gate)
        {
            if (_finished)
            {
                return;
            }

            _finished = true;
            sourceSubscription = _sourceSubscription;
            _sourceSubscription = null;
            detached = TakeAllWatches();
            _pending.Enqueue(terminal);
        }

        Detach(detached);
        sourceSubscription?.Dispose();
        Drain();
    }

    /// <summary>Applies the watch bookkeeping for a change set; call with the gate held.</summary>
    /// <param name="changes">The changes.</param>
    private void ApplyChanges(ChangeSet<T> changes)
    {
        for (var i = 0; i < changes.Count; i++)
        {
            var change = changes[i];
            switch (change.Reason)
            {
                case ChangeReason.Add:
                {
                    Attach(change.Current, change.CurrentIndex);
                    break;
                }

                case ChangeReason.Update:
                {
                    ApplyUpdate(change);
                    break;
                }

                case ChangeReason.Remove:
                {
                    Release(change.Current);
                    break;
                }

                case ChangeReason.Clear:
                {
                    Detach(TakeAllWatches());
                    break;
                }

                default:
                {
                    break;
                }
            }
        }
    }

    /// <summary>Moves a watch from the replaced item to the new one; call with the gate held.</summary>
    /// <param name="change">The update change.</param>
    private void ApplyUpdate(in Change<T> change)
    {
        // Updating an item with itself neither adds nor removes an occurrence, but the item may not have been seen before.
        if (change.Previous is not null && ReferenceEquals(change.Previous, change.Current))
        {
            if (_watches.TryGetValue(change.Current, out var same))
            {
                same.Index = change.CurrentIndex;
                return;
            }

            Attach(change.Current, change.CurrentIndex);
            return;
        }

        // The new item is attached before the old one is released so neither is ever left without its handler.
        Attach(change.Current, change.CurrentIndex);
        if (change.Previous is not null)
        {
            Release(change.Previous);
        }
    }

    /// <summary>Starts watching an item, or counts another occurrence of an item that is already watched; call with the gate held.</summary>
    /// <param name="item">The item.</param>
    /// <param name="index">The index to report in refreshes.</param>
    private void Attach(T item, int index)
    {
        object key = item;
        if (_watches.TryGetValue(key, out var existing))
        {
            existing.Count++;
            existing.Index = index;
            return;
        }

        var watch = new Watch(item, index);
        watch.Handler = (_, args) => OnItemPropertyChanged(watch, args);
        _watches[key] = watch;
        item.PropertyChanged += watch.Handler;
    }

    /// <summary>Stops counting one occurrence of an item and detaches its handler when none remain; call with the gate held.</summary>
    /// <param name="item">The item.</param>
    private void Release(T item)
    {
        object key = item;
        if (!_watches.TryGetValue(key, out var watch))
        {
            return;
        }

        watch.Count--;
        if (watch.Count > 0)
        {
            return;
        }

        _ = _watches.Remove(key);
        Detach(watch);
    }

    /// <summary>Removes every watch from the table; call with the gate held.</summary>
    /// <returns>The removed watches, whose handlers the caller must detach.</returns>
    private List<Watch> TakeAllWatches()
    {
        var all = new List<Watch>(_watches.Count);
        foreach (var watch in _watches.Values)
        {
            all.Add(watch);
        }

        _watches.Clear();
        return all;
    }

    /// <summary>Queues a refresh when a watched item raises a relevant property change.</summary>
    /// <param name="watch">The watch that raised the event.</param>
    /// <param name="args">The event arguments.</param>
    private void OnItemPropertyChanged(Watch watch, PropertyChangedEventArgs args)
    {
        if (!IsRelevant(args))
        {
            return;
        }

        lock (_gate)
        {
            if (_finished || !_watches.TryGetValue(watch.Item, out var current) || !ReferenceEquals(current, watch))
            {
                return;
            }

            _pending.Enqueue(new(new(Change<T>.CreateRefresh(watch.Item, watch.Index)), null, false));
        }

        Drain();
    }

    /// <summary>Tests whether a property change matches the watched property.</summary>
    /// <param name="args">The event arguments.</param>
    /// <returns><see langword="true"/> when a refresh should be emitted.</returns>
    private bool IsRelevant(PropertyChangedEventArgs args) =>
        string.IsNullOrEmpty(_propertyName)
        || string.IsNullOrEmpty(args.PropertyName)
        || string.Equals(args.PropertyName, _propertyName, StringComparison.Ordinal);

    /// <summary>Delivers queued notifications one thread at a time, outside the gate, so the downstream observer sees a serialized sequence.</summary>
    private void Drain()
    {
        lock (_gate)
        {
            if (_delivering)
            {
                return;
            }

            _delivering = true;
        }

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

    /// <summary>Sends one notification to the downstream observer.</summary>
    /// <param name="notification">The notification.</param>
    private void Deliver(in Pending notification)
    {
        if (notification.Error is not null)
        {
            _observer.OnError(notification.Error);
        }
        else if (notification.Completed)
        {
            _observer.OnCompleted();
        }
        else
        {
            _observer.OnNext(notification.Changes);
        }
    }

    /// <summary>A notification waiting to be delivered.</summary>
    /// <param name="Changes">The change set for a value notification.</param>
    /// <param name="Error">The error for an error notification.</param>
    /// <param name="Completed">Whether this is the completion notification.</param>
    private readonly record struct Pending(ChangeSet<T> Changes, Exception? Error, bool Completed);

    /// <summary>Compares objects by reference.</summary>
    private sealed class ReferenceComparer : IEqualityComparer<object>
    {
        /// <summary>Gets the shared instance.</summary>
        internal static readonly ReferenceComparer Instance = new();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool IEqualityComparer<object>.Equals(object? x, object? y) => ReferenceEquals(x, y);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int IEqualityComparer<object>.GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }

    /// <summary>The handler and bookkeeping for one watched item.</summary>
    /// <param name="item">The watched item.</param>
    /// <param name="index">The index reported in refreshes.</param>
    private sealed class Watch(T item, int index)
    {
        /// <summary>Gets the watched item.</summary>
        internal T Item { get; } = item;

        /// <summary>Gets or sets the number of times the item occurs in the source.</summary>
        internal int Count { get; set; } = 1;

        /// <summary>Gets or sets the index reported in refreshes.</summary>
        internal int Index { get; set; } = index;

        /// <summary>Gets or sets the attached handler.</summary>
        internal PropertyChangedEventHandler Handler { get; set; } = static (_, _) => { };
    }
}
