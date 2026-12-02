// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Projects an unordered notification stream into a collection. Incremental changes are applied as they arrive and the
/// projection is rebuilt from the source whenever a notification cannot be applied exactly or the projection drifts.
/// </summary>
/// <typeparam name="TSource">The notification item type.</typeparam>
/// <typeparam name="T">The projected element type.</typeparam>
internal sealed class StreamProjection<TSource, T> : IDisposable, IObserver<VersionedNotification<TSource>>, IObserver<CacheNotify<TSource>>
    where TSource : notnull
{
    /// <summary>The cached property-change notification for the <c>Items</c> property.</summary>
    private static readonly PropertyChangedEventArgs ItemsChangedArgs = new(nameof(Items));

    /// <summary>The cached property-change notification for the <c>Count</c> property.</summary>
    private static readonly PropertyChangedEventArgs CountChangedArgs = new("Count");

    /// <summary>Synchronizes notification producers with the draining consumer.</summary>
    private readonly Lock _gate = new();

    /// <summary>Converts a notification item to a projected element.</summary>
    private readonly Func<TSource, T> _select;

    /// <summary>The source used for size checks, or <see langword="null"/> when the projection cannot rebuild itself.</summary>
    private readonly IReactiveSource<TSource>? _source;

    /// <summary>Whether the source declares that items cannot change in place.</summary>
    private readonly bool _ignoreRefreshes;

    /// <summary>The comparer that finds an element by value, or <see langword="null"/> for the default search.</summary>
    private readonly IEqualityComparer<T>? _itemComparer;

    /// <summary>The comparer that finds the exact occurrence of an element before the search by value, or <see langword="null"/>.</summary>
    private readonly IEqualityComparer<T>? _occurrenceComparer;

    /// <summary>The cached property-change notification.</summary>
    private readonly PropertyChangedEventArgs _changedArgs;

    /// <summary>Stops the target collection once the projection is disposed.</summary>
    private readonly DisposalGate _closeGate = new();

    /// <summary>The retained notifications, created when the first one has to wait.</summary>
    private Queue<PendingNotification<TSource>>? _pending;

    /// <summary>Publishes property-change notifications, created when something first asks for them.</summary>
    private Signal<PropertyChangedEventArgs>? _propertyChanges;

    /// <summary>The observable stream of collection-change notifications, created when something first asks for it.</summary>
    private IObservable<NotifyCollectionChangedEventArgs>? _collectionChanges;

    /// <summary>The subscription to the stream.</summary>
    private IDisposable? _subscription;

    /// <summary>Applies work queued by the owner inside the drain, or <see langword="null"/>.</summary>
    private Func<bool>? _applyQueued;

    /// <summary>Reports whether the owner has queued work, or <see langword="null"/>.</summary>
    private Func<bool>? _hasQueued;

    /// <summary>The handler for stream failures, or <see langword="null"/> to rethrow them.</summary>
    private Action<Exception>? _onError;

    /// <summary>The handler for stream completion, or <see langword="null"/> to ignore it.</summary>
    private Action? _onCompleted;

    /// <summary>The dispatcher that coalesces drains.</summary>
    private ViewDispatcher? _dispatcher;

    /// <summary>The active rules.</summary>
    private ProjectionRules<T> _rules;

    /// <summary>The rules waiting to be applied by the next drain.</summary>
    private ProjectionRules<T>? _pendingRules;

    /// <summary>The number of retained notifications, readable without the lock.</summary>
    private int _pendingCount;

    /// <summary>The notification handed straight to the drain that owns the projection, or <see langword="null"/>. Only the draining thread touches it.</summary>
    private CacheNotify<TSource>? _inline;

    /// <summary>The version of <see cref="_inline"/>.</summary>
    private long _inlineVersion;

    /// <summary>Whether the first build of the target raises no events because nobody can listen yet.</summary>
    private bool _quietFirstFill;

    /// <summary>Whether a request drains on the calling thread at once, so the projection has no dispatcher.</summary>
    private bool _immediate;

    /// <summary>Whether notifications are applied on the calling thread at once, so they can skip the queue.</summary>
    private bool _runsInline;

    /// <summary>The number of source items implied by the notifications applied since the last rebuild.</summary>
    private int _sourceCount;

    /// <summary>The source revision when the stream was subscribed, used to number notifications from sources that do not stamp them.</summary>
    private long _sequenceBase;

    /// <summary>The number of notifications received from the stream.</summary>
    private long _received;

    /// <summary>Notifications numbered up to this revision are already reflected in the last source copy.</summary>
    private long _covered;

    /// <summary>Whether a source copy still has to be confirmed once the notifications that raced with it have arrived.</summary>
    private bool _settlePending;

    /// <summary>Whether a notification was discarded because a source copy already contained it.</summary>
    private bool _droppedCovered;

    /// <summary>Whether a notification was applied since the last source copy.</summary>
    private bool _appliedSinceCopy;

    /// <summary>The number of full source copies made, for tests.</summary>
    private int _resyncCount;

    /// <summary>Non-zero while a drain owns the projection.</summary>
    private int _draining;

    /// <summary>Non-zero when a rebuild from the source was requested.</summary>
    private int _resyncRequested;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Non-zero once a read failed because the source was disposed.</summary>
    private int _sourceGone;

    /// <summary>Initializes a new instance of the <see cref="StreamProjection{TSource, T}"/> class.</summary>
    /// <param name="source">The source, or <see langword="null"/> for a bare stream.</param>
    /// <param name="select">Converts a notification item to a projected element.</param>
    /// <param name="rules">The initial rules.</param>
    /// <param name="changedProperty">The property name raised after each applied drain.</param>
    /// <param name="synchronizeReads">Whether the facade reads the collection independently of the dispatcher.</param>
    /// <param name="itemComparer">Finds an element by value for element types whose default equality allocates, or <see langword="null"/>.</param>
    /// <param name="occurrenceComparer">Finds the exact occurrence of an element whose identity is not its own reference, or <see langword="null"/>.</param>
    internal StreamProjection(
        IReactiveSource<TSource>? source,
        Func<TSource, T> select,
        ProjectionRules<T> rules,
        string changedProperty,
        bool synchronizeReads = false,
        IEqualityComparer<T>? itemComparer = null,
        IEqualityComparer<T>? occurrenceComparer = null)
    {
        ArgumentExceptionHelper.ThrowIfNull(select);
        ArgumentExceptionHelper.ThrowIfNull(rules);

        _source = source;
        _itemComparer = itemComparer;
        _occurrenceComparer = occurrenceComparer;
        _ignoreRefreshes = source is IReactiveSourceWithOptions { Options.ItemsAreImmutable: true };
        _select = select;
        _rules = rules;
        _changedArgs = changedProperty switch
        {
            "Items" => ItemsChangedArgs,
            "Count" => CountChangedArgs,
            _ => new(changedProperty)
        };
        Target = new(synchronizeReads) { Gate = _closeGate };
        Items = new(Target);
    }

    /// <summary>Gets the observable stream of collection-change notifications.</summary>
    internal IObservable<NotifyCollectionChangedEventArgs> CollectionChanges =>
        _collectionChanges ??= FacadeNotificationHelper.ObserveCollectionChanges(Target);

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    internal IObservable<PropertyChangedEventArgs> PropertyChanges => Volatile.Read(ref _propertyChanges) ?? CreatePropertyChanges();

    /// <summary>Gets the read-only projection.</summary>
    internal ReadOnlyObservableCollection<T> Items { get; }

    /// <summary>Gets the mutable projection.</summary>
    internal BatchObservableCollection<T> Target { get; }

    /// <summary>Gets the number of full source copies made so far.</summary>
    internal int ResyncCount => Volatile.Read(ref _resyncCount);

    /// <summary>Gets a value indicating whether the projection was disposed or stopped because its source was disposed.</summary>
    private bool IsDisposed => Volatile.Read(ref _disposed) != 0 || Volatile.Read(ref _sourceGone) != 0;

    /// <summary>Stops observing and releases retained notifications.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Closing the gate stops the target collection from changing or raising anything more, including a drain that is
        // blocked in user code right now. It does not wait, so disposing from a handler or the scheduler thread is safe.
        _closeGate.Close();
        _dispatcher?.Dispose();
        ReleaseSubscription();
        DropPending();
        Interlocked.Exchange(ref _propertyChanges, null)?.Dispose();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(VersionedNotification<TSource> value) => Enqueue(value.Notification, value.Version);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(CacheNotify<TSource> value) => Enqueue(value, null);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => (_onError ?? Rethrow)(error);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => _onCompleted?.Invoke();

    /// <summary>Populates the projection from a snapshot taken before subscribing, then observes the stream.</summary>
    /// <param name="stream">The notification stream.</param>
    /// <param name="initial">The items to filter into the projection.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    internal void StartFromSnapshot(
        IObservable<CacheNotify<TSource>> stream,
        IEnumerable<T>? initial,
        TimeSpan throttle,
        ISequencer scheduler)
    {
        if (initial is not null)
        {
            List<T> matching = [];
            foreach (var item in initial)
            {
                if (_rules.Matches(item))
                {
                    matching.Add(item);
                }
            }

            // This runs inside the owner's constructor, before anyone can listen, so it needs no events.
            Target.Populate(matching);
        }

        Subscribe(stream, throttle, scheduler);
    }

    /// <summary>Observes the stream first and then builds the projection from the source so no change is lost.</summary>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="onError">An optional handler for stream failures.</param>
    /// <param name="onCompleted">An optional handler for stream completion.</param>
    /// <param name="quietFirstFill">Whether the owner guarantees nobody listens to the target yet, so the first build raises no events.</param>
    /// <param name="applyQueued">Applies work the owner queued, such as a window change, inside the drain without rebuilding from the source, or <see langword="null"/>.</param>
    /// <param name="hasQueued">Reports whether the owner has queued work, or <see langword="null"/>.</param>
    internal void StartFromSource(
        TimeSpan throttle,
        ISequencer scheduler,
        Action<Exception>? onError = null,
        Action? onCompleted = null,
        bool quietFirstFill = false,
        Func<bool>? applyQueued = null,
        Func<bool>? hasQueued = null)
    {
        _quietFirstFill = quietFirstFill;
        _applyQueued = applyQueued;
        _hasQueued = hasQueued;
        Subscribe(null, throttle, scheduler, onError, onCompleted);
        try
        {
            Refresh();
        }
        catch
        {
            // The owner's constructor throws, so nobody else can dispose the subscription.
            Dispose();
            throw;
        }
    }

    /// <summary>Queues new rules and rebuilds the projection from the source.</summary>
    /// <param name="rules">The new rules.</param>
    internal void SetRules(ProjectionRules<T> rules)
    {
        Volatile.Write(ref _pendingRules, rules);
        RequestDrain();
    }

    /// <summary>Asks the next drain to rebuild the projection from the source.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RequestResync() => Volatile.Write(ref _resyncRequested, 1);

    /// <summary>Rebuilds the projection from the source on the calling thread.</summary>
    internal void Refresh()
    {
        RequestResync();
        Drain();
    }

    /// <summary>Asks for a drain, on the calling thread when the view applies changes immediately and otherwise on the view scheduler.</summary>
    internal void RequestDrain()
    {
        if (_immediate)
        {
            Drain();
            return;
        }

        Volatile.Read(ref _dispatcher)?.Notify();
    }

    /// <summary>Applies queued work on the calling thread.</summary>
    internal void Drain()
    {
        while (!IsDisposed)
        {
            if (Interlocked.Exchange(ref _draining, 1) != 0)
            {
                return;
            }

            if (!RunOwned())
            {
                return;
            }
        }
    }

    /// <summary>Creates the property-change signal, or returns the one another thread created first.</summary>
    /// <returns>The signal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Signal<PropertyChangedEventArgs> CreatePropertyChanges() => ReactiveViewHelpers.CreateSignal(ref _propertyChanges, ref _disposed);

    /// <summary>Checks whether an item that was not found in the projection still belongs in it.</summary>
    /// <param name="leftovers">The batch occurrence counts after the found items were consumed.</param>
    /// <returns><see langword="true"/> when an item that should have been present was not.</returns>
    internal bool AnyLeftoverMatches(Dictionary<ItemKey<T>, int> leftovers)
    {
        foreach (var pair in leftovers)
        {
            if (pair.Value > 0 && _rules.Matches(pair.Key.Value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Throws a source failure again with its original stack, for a projection that has no error handler.</summary>
    /// <param name="error">The failure.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Rethrow(Exception error) => ExceptionDispatchInfo.Capture(error).Throw();

    /// <summary>Applies queued work and then gives up ownership of the projection.</summary>
    /// <returns><see langword="true"/> when more work arrived and the caller must drain again.</returns>
    private bool RunOwned()
    {
        try
        {
            // Dispose closes the gate of the target collection, so a drain that is still running cannot change it or raise from it.
            if (!IsDisposed && DrainOrStop() && !IsDisposed)
            {
                NotifyChanged();
            }
        }
        finally
        {
            ReleaseInline();

            // The exchange is a full fence, so the work check below cannot read a value older than the release.
            _ = Interlocked.Exchange(ref _draining, 0);
        }

        return HasWork();
    }

    /// <summary>Returns the pooled batch of a notification that was handed to the drain but never applied.</summary>
    private void ReleaseInline()
    {
        _inline?.Batch?.Dispose();
        _inline = null;
    }

    /// <summary>Subscribes to the stream and prepares the dispatcher.</summary>
    /// <param name="stream">The notification stream for a projection without a source.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="onError">An optional handler for stream failures.</param>
    /// <param name="onCompleted">An optional handler for stream completion.</param>
    private void Subscribe(
        IObservable<CacheNotify<TSource>>? stream,
        TimeSpan throttle,
        ISequencer scheduler,
        Action<Exception>? onError = null,
        Action? onCompleted = null)
    {
        ArgumentExceptionHelper.ThrowIfNull(scheduler);

        // Applying on the calling thread needs no dispatcher, so the view does not allocate one.
        _immediate = ViewDispatcher.IsImmediate(scheduler, throttle);
        if (!_immediate)
        {
            _dispatcher = new(scheduler, throttle, Drain);
        }

        _onError = onError;
        _onCompleted = onCompleted;
        if (_source is IVersionedSnapshotSource<TSource> versioned)
        {
            _runsInline = _immediate;
            KeepSubscription(versioned.VersionedStream.Subscribe((IObserver<VersionedNotification<TSource>>)this));
            return;
        }

        _sequenceBase = _source?.Version ?? 0;
        stream ??= _source?.Stream;
        ArgumentExceptionHelper.ThrowIfNull(stream);
        KeepSubscription(stream.Subscribe((IObserver<CacheNotify<TSource>>)this));
    }

    /// <summary>Remembers the stream subscription, releasing it at once when the projection already stopped.</summary>
    /// <param name="subscription">The stream subscription.</param>
    private void KeepSubscription(IDisposable subscription)
    {
        Volatile.Write(ref _subscription, subscription);
        if (IsDisposed)
        {
            ReleaseSubscription();
        }
    }

    /// <summary>Releases the stream subscription once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReleaseSubscription() => Interlocked.Exchange(ref _subscription, null)?.Dispose();

    /// <summary>Retains a notification and asks for a drain.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="knownVersion">The version the source published with the notification, or <see langword="null"/> to derive it.</param>
    private void Enqueue(CacheNotify<TSource> notification, long? knownVersion)
    {
        if (knownVersion is { } version && TryApplyInline(notification, version))
        {
            return;
        }

        EnqueueRetained(notification, knownVersion);
    }

    /// <summary>
    /// Applies a notification on the calling thread without queueing it, when the view applies changes immediately and nobody
    /// else is draining. The projection's own queue is skipped, so this costs no lock.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="version">The version the source published with the notification.</param>
    /// <returns><see langword="true"/> when the notification was handed to a drain owned by the caller.</returns>
    private bool TryApplyInline(CacheNotify<TSource> notification, long version)
    {
        if (!_runsInline || (_ignoreRefreshes && notification.Action == CacheAction.Refreshed) || Interlocked.CompareExchange(ref _draining, 1, 0) != 0)
        {
            return false;
        }

        // Retained notifications arrived earlier, so this one is queued behind them to keep the delivery order.
        if (HasWork())
        {
            EnqueueRetained(notification, version);
        }
        else
        {
            _inline = notification;
            _inlineVersion = version;
        }

        if (RunOwned())
        {
            Drain();
        }

        return true;
    }

    /// <summary>Retains a notification and asks for a drain.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="knownVersion">The version the source published with the notification, or <see langword="null"/> to derive it.</param>
    private void EnqueueRetained(CacheNotify<TSource> notification, long? knownVersion)
    {
        bool accepted;
        lock (_gate)
        {
            accepted = !IsDisposed;
            if (accepted)
            {
                // A versioned source supplies the committed revision. For other sources, preserve the legacy sequence estimate.
                _received++;
                accepted = !_ignoreRefreshes || notification.Action != CacheAction.Refreshed;
                if (accepted)
                {
                    var version = knownVersion ?? (_source is IReactiveList<TSource> ? _source.Version : _sequenceBase + _received);
                    var pending = _pending ??= new();
                    pending.Enqueue(new(notification, version));
                    Volatile.Write(ref _pendingCount, pending.Count);
                }
            }
        }

        if (!accepted)
        {
            notification.Batch?.Dispose();
            return;
        }

        RequestDrain();
    }

    /// <summary>Gets whether more work arrived while draining.</summary>
    /// <returns><see langword="true"/> when another drain pass is needed.</returns>
    private bool HasWork() =>
        Volatile.Read(ref _resyncRequested) != 0
        || Volatile.Read(ref _pendingRules) is not null
        || Volatile.Read(ref _pendingCount) != 0
        || _hasQueued?.Invoke() == true;

    /// <summary>Takes the notification handed straight to the drain, or else the next retained one.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="true"/> when one was available.</returns>
    private bool TakeNext(out CacheNotify<TSource> notification)
    {
        if (_inline is not { } inline)
        {
            return TryTake(out notification);
        }

        notification = inline;
        _inline = null;
        if (_inlineVersion > _covered)
        {
            return true;
        }

        // The last source copy already includes this change, but listeners still hear that the source changed.
        notification.Batch?.Dispose();
        _droppedCovered = true;
        return TryTake(out notification);
    }

    /// <summary>Takes the next retained notification.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="true"/> when one was available.</returns>
    private bool TryTake(out CacheNotify<TSource> notification)
    {
        while (TryDequeueRetained(out var next))
        {
            if (next.Version > _covered)
            {
                notification = next.Notification;
                return true;
            }

            // The last source copy already includes this change, but listeners still hear that the source changed.
            next.Notification.Batch?.Dispose();
            _droppedCovered = true;
        }

        notification = null!;
        return false;
    }

    /// <summary>Takes the oldest retained notification, skipping the lock when none is retained.</summary>
    /// <param name="next">The oldest retained notification.</param>
    /// <returns><see langword="true"/> when one was taken.</returns>
    private bool TryDequeueRetained(out PendingNotification<TSource> next)
    {
        if (Volatile.Read(ref _pendingCount) == 0)
        {
            next = default;
            return false;
        }

        lock (_gate)
        {
            return PendingNotificationQueue.TryDequeue(_pending, ref _pendingCount, out next);
        }
    }

    /// <summary>Publishes the change notification, tolerating a disposal that races with the publication.</summary>
    private void NotifyChanged()
    {
        if (Volatile.Read(ref _propertyChanges) is not { HasObservers: true } signal)
        {
            return;
        }

        // Publishing inside the gate means Dispose waits for it, so nothing is raised after Dispose returns.
        ReactiveViewHelpers.PublishChange(signal, _closeGate, _changedArgs, ref _disposed);
    }

    /// <summary>Applies every queued change, and stops quietly when a read of the source fails because the source was disposed.</summary>
    /// <returns><see langword="true"/> when the projection may have changed.</returns>
    private bool DrainOrStop()
    {
        try
        {
            return DrainCore();
        }
        catch (ObjectDisposedException) when (_source?.IsDisposed == true)
        {
            // The view keeps its last items. Nothing more can be read, so release the subscription and drop what is queued.
            Volatile.Write(ref _sourceGone, 1);
            Volatile.Read(ref _dispatcher)?.Dispose();
            ReleaseSubscription();
            DropPending();
            return false;
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref _disposed) != 0)
        {
            // Disposal closed the target collection part way through this drain, so the rest of it is abandoned.
            return false;
        }
    }

    /// <summary>Returns the pooled batches of every retained notification.</summary>
    private void DropPending()
    {
        lock (_gate)
        {
            while (_pending is { Count: > 0 } pending)
            {
                pending.Dequeue().Notification.Batch?.Dispose();
            }

            Volatile.Write(ref _pendingCount, 0);
        }
    }

    /// <summary>Applies every queued change.</summary>
    /// <returns><see langword="true"/> when the projection may have changed.</returns>
    private bool DrainCore()
    {
        var changed = false;
        do
        {
            AdoptPendingRules();
            changed |= _applyQueued?.Invoke() == true;
            var anomaly = ApplyPending(ref changed);
            var settle = _settlePending && _appliedSinceCopy;
            if (anomaly || Volatile.Read(ref _resyncRequested) != 0 || NeedsVerificationRebuild() || settle)
            {
                _ = Interlocked.Exchange(ref _resyncRequested, 0);
                Resync(settle && !anomaly, anomaly);
                changed = true;
            }
        }
        while (!IsDisposed && HasWork());

        return changed;
    }

    /// <summary>Switches to rules queued by <see cref="SetRules"/> and asks for a rebuild with them.</summary>
    private void AdoptPendingRules()
    {
        // The plain read keeps the exchange, which is a full fence, off the path where no rules were queued.
        if (Volatile.Read(ref _pendingRules) is null || Interlocked.Exchange(ref _pendingRules, null) is not { } rules)
        {
            return;
        }

        _rules = rules;
        Volatile.Write(ref _resyncRequested, 1);
    }

    /// <summary>Applies the retained notifications in arrival order.</summary>
    /// <param name="changed">Set when a notification was applied.</param>
    /// <returns><see langword="true"/> when a notification could not be applied exactly.</returns>
    private bool ApplyPending(ref bool changed)
    {
        var anomaly = false;
        while (!IsDisposed && TakeNext(out var notification))
        {
            try
            {
                anomaly |= Apply(notification);
            }
            finally
            {
                notification.Batch?.Dispose();
            }

            changed = true;
            _appliedSinceCopy = true;

            // Later changes cannot be published against an invalid projection. Their versions tell us which
            // ones are already covered by the replacement snapshot.
            if (anomaly && _source is IVersionedSnapshotSource<TSource>)
            {
                return true;
            }
        }

        if (_droppedCovered)
        {
            _droppedCovered = false;
            changed = true;
        }

        return anomaly;
    }

    /// <summary>Checks the projection against the source size once the retained notifications are applied.</summary>
    /// <returns><see langword="true"/> when the projection has drifted and must be rebuilt.</returns>
    /// <remarks>A mismatch can also mean later notifications are still in flight. A rebuild is then harmless because the
    /// next notification triggers another check, so the projection settles once the source goes quiet.</remarks>
    private bool NeedsVerificationRebuild()
    {
        // A versioned source applies every change exactly once on top of a consistent copy, so a size difference only
        // means later changes have not arrived yet and never needs a copy to settle.
        if (_source is null or IVersionedSnapshotSource<TSource> || _rules.Snapshot is null)
        {
            return false;
        }

        return _rules.ExpectedCount is { } expected
            ? Target.Count != expected()
            : _sourceCount != _source.Count;
    }

    /// <summary>Rebuilds the projection from the source.</summary>
    /// <param name="confirming">Whether this copy only confirms an earlier one.</param>
    /// <param name="anomaly">Whether a notification could not be applied exactly.</param>
    private void Resync(bool confirming, bool anomaly)
    {
        if (_rules.Snapshot is not { } snapshot)
        {
            return;
        }

        var result = snapshot();
        if (anomaly && _source is IVersionedSnapshotSource<TSource>)
        {
            // A rebuild after a change that could not be applied is published as one atomic replacement, so no listener sees a half-rebuilt view.
            Target.ReplaceAll(result.Items);
        }
        else if (_quietFirstFill && _resyncCount == 0 && Target.Count == 0)
        {
            // The owner said nobody can listen before its constructor returns, so the first build needs no events.
            Target.Populate(result.Items);
        }
        else
        {
            Target.ReconcileTo(result.Items);
        }

        _sourceCount = result.SourceCount;
        _covered = result.Version;
        _appliedSinceCopy = false;
        _resyncCount++;

        // A write that landed in the source but had not yet been announced when the copy was taken is announced later and
        // applied on top of the copy. One confirming copy after those announcements settles that for legacy sources.
        _settlePending = !confirming && _source is not IReactiveList<TSource> and not IVersionedSnapshotSource<TSource>;
    }

    /// <summary>Applies one notification to the projection.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="true"/> when the projection can no longer be trusted and must be rebuilt.</returns>
    private bool Apply(CacheNotify<TSource> notification) =>
        notification.Action switch
        {
            CacheAction.Added => ApplyAdded(notification),
            CacheAction.Removed => ApplyRemoved(notification),
            CacheAction.Updated => ApplyUpdated(notification),
            CacheAction.Refreshed => ApplyRefreshed(notification),
            CacheAction.Cleared => ApplyCleared(),
            CacheAction.Reset => ApplyReset(notification.Batch),
            CacheAction.BatchAdded => ApplyBatch(notification, adding: true),
            CacheAction.BatchRemoved => ApplyBatch(notification, adding: false),
            CacheAction.BatchOperation => ApplyBatchOperation(notification),
            _ => false
        };

    /// <summary>Applies an added item.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool ApplyAdded(CacheNotify<TSource> notification)
    {
        if (notification.Item is not { } raw)
        {
            return false;
        }

        _sourceCount++;
        var item = _select(raw);
        if (_rules.Matches(item))
        {
            Target.Add(item);
        }

        return false;
    }

    /// <summary>Applies a removed item.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool ApplyRemoved(CacheNotify<TSource> notification)
    {
        if (notification.Item is not { } raw)
        {
            return false;
        }

        _sourceCount--;
        return !RemoveOne(_select(raw)) && _source is not null && _rules.Matches(_select(raw));
    }

    /// <summary>Applies an updated item.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool ApplyUpdated(CacheNotify<TSource> notification)
    {
        var hasPrevious = _rules.PreviousIsReliable && notification.Previous is not null;
        if (!hasPrevious && _source is not null && _rules.SameEntry is null)
        {
            // Nothing says which element was replaced.
            return true;
        }

        var current = notification.Item is { } raw ? _select(raw) : default(T?);
        if (!hasPrevious)
        {
            return StoreUpdate(FindEntry(current), current, mayAdd: _rules.SameEntry is not null, previousMatched: false);
        }

        var previous = _select(notification.Previous!);
        return StoreUpdate(IndexOf(previous), current, mayAdd: true, _rules.Matches(previous));
    }

    /// <summary>Finds the element for the same entry as <paramref name="current"/> when the rules can identify entries.</summary>
    /// <param name="current">The updated element.</param>
    /// <returns>The index, or -1.</returns>
    private int FindEntry(T? current)
    {
        if (current is null)
        {
            return -1;
        }

        if (_rules.SameEntry is not { } sameEntry)
        {
            return IndexOf(current);
        }

        for (var i = 0; i < Target.Count; i++)
        {
            if (sameEntry(Target[i], current))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Stores the outcome of an update.</summary>
    /// <param name="index">The index of the replaced occurrence, or -1.</param>
    /// <param name="current">The new item, or <see langword="null"/> when the update carried none.</param>
    /// <param name="mayAdd">Whether an item that is not yet present may be added, which needs the update to identify what it replaced.</param>
    /// <param name="previousMatched">Whether the replaced item belonged in the projection, so it should have been found.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool StoreUpdate(int index, T? current, bool mayAdd, bool previousMatched)
    {
        if (current is null || !_rules.Matches(current))
        {
            if (index >= 0)
            {
                Target.RemoveAt(index);
            }

            return index < 0 && previousMatched && _source is not null;
        }

        if (index >= 0)
        {
            Target[index] = current;
            return false;
        }

        if (mayAdd)
        {
            Target.Add(current);
        }

        return previousMatched && _source is not null;
    }

    /// <summary>Applies an in-place refresh.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool ApplyRefreshed(CacheNotify<TSource> notification)
    {
        if (notification.Item is not { } raw)
        {
            return false;
        }

        var item = _select(raw);
        var index = IndexOf(item);
        var matches = _rules.Matches(item);
        if (index < 0 && matches)
        {
            Target.Add(item);
        }
        else if (index >= 0 && !matches)
        {
            Target.RemoveAt(index);
        }

        return false;
    }

    /// <summary>Applies a clear.</summary>
    /// <returns>Always <see langword="false"/>.</returns>
    private bool ApplyCleared()
    {
        _sourceCount = 0;
        Target.Clear();
        return false;
    }

    /// <summary>Applies a batch of added or removed items.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="adding">Whether the items were added.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool ApplyBatch(CacheNotify<TSource> notification, bool adding)
    {
        if (notification.Batch is not { } batch)
        {
            return _source is not null;
        }

        if (!adding && batch.Count > Target.ResetLimit)
        {
            var countedAnomaly = RemoveBatchByCounting(batch);
            _sourceCount -= batch.Count;
            return countedAnomaly;
        }

        var anomaly = ApplyBatchItems(batch, adding);
        _sourceCount += adding ? batch.Count : -batch.Count;
        return anomaly;
    }

    /// <summary>Adds or removes each item of a batch one at a time inside one batch scope.</summary>
    /// <param name="batch">The batch.</param>
    /// <param name="adding">Whether the items were added.</param>
    /// <returns>Whether a removed item that belonged in the projection was not there.</returns>
    private bool ApplyBatchItems(PooledBatch<TSource> batch, bool adding)
    {
        var anomaly = false;
        Target.BeginBatch(batch.Count);
        try
        {
            for (var i = 0; i < batch.Count; i++)
            {
                var item = _select(batch.Items[i]);
                if (adding)
                {
                    if (_rules.Matches(item))
                    {
                        Target.Add(item);
                    }
                }
                else if (!RemoveOne(item) && _source is not null && _rules.Matches(item))
                {
                    anomaly = true;
                }
            }
        }
        finally
        {
            Target.EndBatch();
        }

        return anomaly;
    }

    /// <summary>
    /// Removes a large batch in one pass over the projection instead of one search per item, and replaces the projection
    /// with one reset. Every item of the batch is removed wherever it is, whether or not the rules still accept it, the
    /// way a single removal does.
    /// </summary>
    /// <param name="batch">The removed items.</param>
    /// <returns>Whether a removed item that belonged in the projection was not there.</returns>
    private bool RemoveBatchByCounting(PooledBatch<TSource> batch)
    {
        var counts = new Dictionary<ItemKey<T>, int>(batch.Count, ItemComparison.SameItemComparer<T>());
        for (var i = 0; i < batch.Count; i++)
        {
            DictionaryCompat.Increment(counts, new(_select(batch.Items[i])));
        }

        // Walk from the end so the last occurrences leave, the same ones a removal of a single item takes.
        var survivors = new List<T>(Target.Count);
        var remaining = batch.Count;
        for (var i = Target.Count - 1; i >= 0; i--)
        {
            var item = Target[i];
            if (remaining > 0 && DictionaryCompat.TryConsume(counts, new(item)))
            {
                remaining--;
                continue;
            }

            survivors.Add(item);
        }

        if (remaining < batch.Count)
        {
            survivors.Reverse();
            Target.ReplaceAll(survivors);
        }

        return remaining > 0 && _source is not null && AnyLeftoverMatches(counts);
    }

    /// <summary>Applies a whole-collection operation, which carries no usable detail when the source is known.</summary>
    /// <param name="notification">The notification.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private bool ApplyBatchOperation(CacheNotify<TSource> notification)
    {
        if (_source is not null)
        {
            return true;
        }

        if (notification.Batch is not { } batch)
        {
            return false;
        }

        for (var i = 0; i < batch.Count; i++)
        {
            var item = _select(batch.Items[i]);
            if (_rules.Matches(item))
            {
                Target.Add(item);
            }
        }

        return false;
    }

    /// <summary>Replaces the projection with the contents of a reset batch.</summary>
    /// <param name="batch">The source snapshot.</param>
    /// <returns>Whether the source must be read again.</returns>
    private bool ApplyReset(PooledBatch<TSource>? batch)
    {
        if (batch is null)
        {
            return _source is not null;
        }

        _sourceCount = batch.Count;
        List<T> items = [with(batch.Count)];
        for (var i = 0; i < batch.Count; i++)
        {
            var item = _select(batch.Items[i]);
            if (_rules.Matches(item))
            {
                items.Add(item);
            }
        }

        Target.ReplaceAll(items);
        return false;
    }

    /// <summary>Removes the first occurrence of an item, preferring reference identity.</summary>
    /// <param name="item">The item to remove.</param>
    /// <returns><see langword="true"/> when an occurrence was removed.</returns>
    private bool RemoveOne(T item)
    {
        var index = IndexOf(item);
        if (index < 0)
        {
            return false;
        }

        Target.RemoveAt(index);
        return true;
    }

    /// <summary>Finds an occurrence, preferring reference identity over value equality.</summary>
    /// <param name="item">The item to find.</param>
    /// <returns>The index, or -1.</returns>
    private int IndexOf(T item)
    {
        // Two elements can be equal by value yet stand for different source items, so the exact occurrence wins when it is present.
        if (_occurrenceComparer is { } occurrence && Target.FindLast(item, occurrence) is >= 0 and var exact)
        {
            return exact;
        }

        return _itemComparer is null ? Target.FindLast(item) : Target.FindLast(item, _itemComparer);
    }
}
