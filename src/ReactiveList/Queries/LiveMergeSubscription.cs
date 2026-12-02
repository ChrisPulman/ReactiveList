// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>
/// Subscribes to one observable per item a query includes and merges their values into one observer. An item's observable is subscribed
/// when the item enters the query and unsubscribed exactly once when it leaves, is replaced, or the subscription ends.
/// </summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
/// <typeparam name="TResult">The merged value type.</typeparam>
internal sealed class LiveMergeSubscription<TRaw, T, TResult> : IDisposable
    where TRaw : notnull
    where T : notnull
{
    /// <summary>Creates and compares entries.</summary>
    private readonly LiveBinding<TRaw, T> _binding;

    /// <summary>Creates the observable of an item.</summary>
    private readonly Func<T, IObservable<TResult>> _selector;

    /// <summary>Serializes the values of every item for the observer.</summary>
    private readonly SerializedObserver<TResult> _output;

    /// <summary>Forwards an item's value.</summary>
    private readonly Action<TResult> _onNext;

    /// <summary>Ends the merge when an item's observable fails.</summary>
    private readonly Action<Exception> _onError;

    /// <summary>Observes the source and holds the included entries.</summary>
    private readonly StreamProjection<TRaw, LiveEntry<TRaw, T>> _projection;

    /// <summary>The included entries in the order the projection holds them.</summary>
    private readonly List<LiveEntry<TRaw, T>> _mirror = [];

    /// <summary>Lets disposal wait for a change running on another thread and stops later changes.</summary>
    private readonly DisposalGate _gate = new();

    /// <summary>Non-zero while a change or a disposal owns the mirror.</summary>
    private int _mirrorOwner;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="LiveMergeSubscription{TRaw, T, TResult}"/> class.</summary>
    /// <param name="observer">The observer that receives the merged values.</param>
    /// <param name="source">The source.</param>
    /// <param name="binding">Creates and compares entries.</param>
    /// <param name="selector">Creates the observable of an item.</param>
    internal LiveMergeSubscription(
        IObserver<TResult> observer,
        IReactiveSource<TRaw> source,
        LiveBinding<TRaw, T> binding,
        Func<T, IObservable<TResult>> selector)
    {
        _binding = binding;
        _selector = selector;
        _output = new(observer);
        _onNext = _output.OnNext;
        _onError = OnInnerError;
        var rules = ViewSourceRules.Create(
            source,
            binding.CreateEntry,
            LiveBinding<TRaw, T>.Matches,
            binding.SameRaw is null ? null : binding.SameEntry,
            previousIsReliable: binding.SameRaw is null);
        _projection = new(source, binding.CreateEntry, rules, "Count", occurrenceComparer: binding.Occurrence);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _projection.Target.CollectionChanged -= OnTargetChanged;
        _projection.Dispose();
        _output.Stop();
        _gate.Close();
        SweepMirror();
    }

    /// <summary>Starts observing the source.</summary>
    /// <param name="source">The source.</param>
    internal void Start(IReactiveSource<TRaw> source)
    {
        if (source.IsDisposed)
        {
            OnSourceCompleted();
            return;
        }

        _projection.Target.CollectionChanged += OnTargetChanged;
        try
        {
            _projection.StartFromSource(TimeSpan.Zero, ReactiveListScheduler.Immediate, _onError, OnSourceCompleted);
        }
        catch (ObjectDisposedException) when (source.IsDisposed)
        {
            OnSourceCompleted();
        }
    }

    /// <summary>Mirrors one change of the projection's entries into the subscriptions.</summary>
    /// <param name="sender">The projection's collection.</param>
    /// <param name="e">The change.</param>
    internal void OnTargetChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Disposal closes the gate and waits for a change running on another thread, so no subscription is made or released after it returns.
        if (!_gate.TryEnter())
        {
            return;
        }

        try
        {
            ApplyOwnedChange(e);
        }
        finally
        {
            _gate.Exit();
        }
    }

    /// <summary>Unsubscribes from the observable of an entry, once.</summary>
    /// <param name="entry">The entry.</param>
    private static void Detach(LiveEntry<TRaw, T> entry)
    {
        var subscription = entry.Subscription;
        entry.Subscription = null;
        subscription?.Dispose();
    }

    /// <summary>Completes the merged sequence and releases every item subscription because the source ended.</summary>
    private void OnSourceCompleted()
    {
        // The serialized output ignores a completion once the merge was disposed, so no disposal check is needed here.
        _output.OnCompleted();
        Dispose();
    }

    /// <summary>Ends the merge because an item's observable failed.</summary>
    /// <param name="error">The failure.</param>
    private void OnInnerError(Exception error)
    {
        _output.OnError(error);
        Dispose();
    }

    /// <summary>Subscribes to the observable of an entry.</summary>
    /// <param name="entry">The entry.</param>
    private void Attach(LiveEntry<TRaw, T> entry)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            var subscription = _selector(entry.Value).Subscribe(_onNext, _onError, static () => { });
            if (Volatile.Read(ref _disposed) != 0)
            {
                subscription.Dispose();
                return;
            }

            entry.Subscription = subscription;
        }
        catch (Exception ex)
        {
            OnInnerError(ex);
        }
    }

    /// <summary>
    /// Unsubscribes from every entry of the mirror unless a change is being applied to it, in which case that change does so when it ends.
    /// Whoever holds the mirror is the only one that touches it, so a disposal on another thread cannot race a drain.
    /// </summary>
    private void SweepMirror()
    {
        if (Interlocked.CompareExchange(ref _mirrorOwner, 1, 0) != 0)
        {
            return;
        }

        try
        {
            for (var i = 0; i < _mirror.Count; i++)
            {
                Detach(_mirror[i]);
            }

            _mirror.Clear();
        }
        finally
        {
            _ = Interlocked.Exchange(ref _mirrorOwner, 0);
        }
    }

    /// <summary>Applies a change while owning the mirror, and releases the subscriptions if the merge was disposed meanwhile.</summary>
    /// <param name="e">The change.</param>
    private void ApplyOwnedChange(NotifyCollectionChangedEventArgs e)
    {
        if (Interlocked.CompareExchange(ref _mirrorOwner, 1, 0) != 0)
        {
            // A disposal is sweeping the mirror.
            return;
        }

        try
        {
            ApplyChange(e);
        }
        finally
        {
            // The full fence orders the release before the disposal check, which pairs with the disposer's claim after it sets the flag.
            _ = Interlocked.Exchange(ref _mirrorOwner, 0);
        }

        if (Volatile.Read(ref _disposed) != 0)
        {
            SweepMirror();
        }
    }

    /// <summary>Applies one change of the projection's entries to the mirror and the subscriptions.</summary>
    /// <param name="e">The change.</param>
    private void ApplyChange(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
        {
            AddEntries(e.NewItems, e.NewStartingIndex);
        }
        else if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems is not null)
        {
            RemoveEntries(e.OldItems.Count, e.OldStartingIndex);
        }
        else if (e.Action == NotifyCollectionChangedAction.Replace && e.NewItems is not null)
        {
            Replace(e.NewStartingIndex, (LiveEntry<TRaw, T>)e.NewItems[0]!);
        }
        else
        {
            Reset();
        }
    }

    /// <summary>Subscribes to entries that entered the projection.</summary>
    /// <param name="added">The new entries.</param>
    /// <param name="startIndex">The index of the first one.</param>
    private void AddEntries(IList added, int startIndex)
    {
        for (var i = 0; i < added.Count; i++)
        {
            var entry = (LiveEntry<TRaw, T>)added[i]!;
            entry.Resolve();
            _mirror.Insert(startIndex + i, entry);
            Attach(entry);
        }
    }

    /// <summary>Unsubscribes from entries that left the projection.</summary>
    /// <param name="count">The number of entries.</param>
    /// <param name="startIndex">The index of the first one.</param>
    private void RemoveEntries(int count, int startIndex)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            var index = startIndex + i;
            var removed = _mirror[index];
            _mirror.RemoveAt(index);
            Detach(removed);
        }
    }

    /// <summary>Swaps the entry at an index, keeping the subscription when it is the same source item.</summary>
    /// <param name="index">The index.</param>
    /// <param name="replacement">The new entry.</param>
    private void Replace(int index, LiveEntry<TRaw, T> replacement)
    {
        replacement.Resolve();
        var old = _mirror[index];
        _mirror[index] = replacement;
        if (_binding.Identity.Equals(old.Raw, replacement.Raw) && old.Subscription is not null)
        {
            replacement.Subscription = old.Subscription;
            old.Subscription = null;
            return;
        }

        Detach(old);
        Attach(replacement);
    }

    /// <summary>Matches the subscriptions to a rebuilt projection, keeping those of items that are still present.</summary>
    private void Reset()
    {
        var previous = new Dictionary<TRaw, Queue<LiveEntry<TRaw, T>>>(_binding.Identity);
        for (var i = 0; i < _mirror.Count; i++)
        {
            var old = _mirror[i];
            if (previous.TryGetValue(old.Raw, out var queue))
            {
                queue.Enqueue(old);
                continue;
            }

            queue = new();
            queue.Enqueue(old);
            previous.Add(old.Raw, queue);
        }

        _mirror.Clear();
        var target = _projection.Target;
        for (var i = 0; i < target.Count && Volatile.Read(ref _disposed) == 0; i++)
        {
            var entry = target[i];
            entry.Resolve();
            _mirror.Add(entry);
            if (previous.TryGetValue(entry.Raw, out var queue) && queue.Count > 0)
            {
                var old = queue.Dequeue();
                entry.Subscription = old.Subscription;
                old.Subscription = null;
            }
            else
            {
                Attach(entry);
            }
        }

        foreach (var queue in previous.Values)
        {
            while (queue.Count > 0)
            {
                Detach(queue.Dequeue());
            }
        }
    }
}
