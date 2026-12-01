// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Drains retained source notifications into a sink with a single consumer at a time.</summary>
/// <typeparam name="T">The non-nullable source element type.</typeparam>
internal sealed class ViewMirrorPump<T> : IDisposable
    where T : notnull
{
    /// <summary>The cached count change notification.</summary>
    private static readonly PropertyChangedEventArgs CountChangedArgs = new("Count");

    /// <summary>The source being projected.</summary>
    private readonly IReactiveSource<T> _source;

    /// <summary>Publishes property-change notifications when subscribed.</summary>
    private readonly Signal<PropertyChangedEventArgs> _propertyChanges = new();

    /// <summary>The subscription to the source stream.</summary>
    private readonly MultipleDisposable _disposables = [];

    /// <summary>The sink that receives structural changes, set by <see cref="Start"/>.</summary>
    private IViewMirrorSink<T>? _sink;

    /// <summary>Applies work queued by the owner before notifications are consumed, or <see langword="null"/>.</summary>
    private Func<bool>? _applyQueued;

    /// <summary>Reports whether the owner has queued work, or <see langword="null"/>.</summary>
    private Func<bool>? _hasQueued;

    /// <summary>The dispatcher that coalesces drains.</summary>
    private ViewDispatcher? _dispatcher;

    /// <summary>Whether notifications are applied on the calling thread at once, so they can skip the queue.</summary>
    private bool _runsInline;

    /// <summary>Non-zero while a drain owns the projection.</summary>
    private int _draining;

    /// <summary>Non-zero when a rebuild from the live source was requested.</summary>
    private int _resetRequested;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Non-zero once a read failed because the source was disposed.</summary>
    private int _sourceGone;

    /// <summary>Initializes a new instance of the <see cref="ViewMirrorPump{T}"/> class.</summary>
    /// <param name="source">The source to mirror.</param>
    internal ViewMirrorPump(IReactiveSource<T> source)
    {
        ArgumentExceptionHelper.ThrowIfNull(source);

        _source = source;
        if (source is IVersionedSnapshotSource<T> versioned)
        {
            // Subscribe before copying so every change after the copy is delivered with a version above the copy's.
            Buffer = new(source, takeSnapshot: false);
            _disposables.Add(versioned.VersionedStream.Subscribe(OnVersionedNotification));
            try
            {
                Buffer.Reset();
            }
            catch
            {
                // A constructor that throws leaves nobody to dispose the subscription.
                _disposables.Dispose();
                throw;
            }

            return;
        }

        Buffer = new(source);
    }

    /// <summary>Gets the observable stream of property-change notifications.</summary>
    internal IObservable<PropertyChangedEventArgs> PropertyChanges => _propertyChanges;

    /// <summary>Gets the retained notifications and ordered source mirror.</summary>
    internal ViewChangeBuffer<T> Buffer { get; }

    /// <summary>Gets the gate that stops the sink collections once the pump is disposed.</summary>
    internal DisposalGate Gate { get; } = new();

    /// <summary>Gets a value indicating whether the pump was disposed.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Gets a value indicating whether the pump was disposed or stopped because its source was disposed.</summary>
    private bool IsStopped => Volatile.Read(ref _disposed) != 0 || Volatile.Read(ref _sourceGone) != 0;

    /// <summary>Stops observing and releases retained notifications.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Closing the gate stops the sink collections from changing or raising anything more, including a drain that is
        // blocked in user code right now. It does not wait, so disposing from a handler or the scheduler thread is safe.
        Gate.Close();
        Volatile.Read(ref _dispatcher)?.Dispose();
        _disposables.Dispose();
        Buffer.Dispose();
        _propertyChanges.Dispose();
    }

    /// <summary>Starts observing the source.</summary>
    /// <param name="sink">The sink that receives structural changes.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies changes.</param>
    /// <param name="applyQueued">Applies work queued by the owner, or <see langword="null"/>.</param>
    /// <param name="hasQueued">Reports whether the owner has queued work, or <see langword="null"/>.</param>
    /// <param name="coverSubscriptionGap">Whether to rebuild from the source after subscribing a source that was copied before it could be subscribed, so a change in between is not lost.</param>
    internal void Start(
        IViewMirrorSink<T> sink,
        TimeSpan throttle,
        ISequencer scheduler,
        Func<bool>? applyQueued = null,
        Func<bool>? hasQueued = null,
        bool coverSubscriptionGap = false)
    {
        ArgumentExceptionHelper.ThrowIfNull(sink);
        ArgumentExceptionHelper.ThrowIfNull(scheduler);
        _sink = sink;
        _applyQueued = applyQueued;
        _hasQueued = hasQueued;

        // The exchange is a full fence, so a request that saw no dispatcher is seen by the work check below.
        var dispatcher = new ViewDispatcher(scheduler, throttle, Drain);
        _ = Interlocked.Exchange(ref _dispatcher, dispatcher);

        // Set after the sink, so a notification applied inline always finds it.
        Volatile.Write(ref _runsInline, dispatcher.RunsInline && _source is IVersionedSnapshotSource<T>);
        if (_source is IVersionedSnapshotSource<T>)
        {
            // Already subscribed by the constructor; changes and requests that arrived since then are waiting.
            if (HasWork())
            {
                dispatcher.Notify();
            }

            return;
        }

        _disposables.Add(_source.Stream.Subscribe(OnSourceNotification));
        if (coverSubscriptionGap)
        {
            Refresh();
        }
    }

    /// <summary>Rebuilds the sink from the live source on the calling thread.</summary>
    internal void Refresh()
    {
        Volatile.Write(ref _resetRequested, 1);
        Drain();
    }

    /// <summary>Asks for a drain on the view scheduler.</summary>
    internal void RequestDrain()
    {
        // Pairs with the fence in Start: either this sees the dispatcher or Start sees the work that was queued first.
        Interlocked.MemoryBarrier();
        Volatile.Read(ref _dispatcher)?.Notify();
    }

    /// <summary>Applies queued work on the calling thread.</summary>
    internal void Drain()
    {
        while (!IsStopped)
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

    /// <summary>Applies queued work and then gives up ownership of the projection.</summary>
    /// <returns><see langword="true"/> when more work arrived and the caller must drain again.</returns>
    private bool RunOwned()
    {
        try
        {
            // Dispose closes the gate of the sink collections, so a drain that is still running cannot change them or raise from them.
            if (!IsStopped && DrainOrStop() && !IsStopped)
            {
                NotifyCountChanged();
            }
        }
        finally
        {
            Buffer.ReleaseInline();

            // The exchange is a full fence, so the work check below cannot read a value older than the release.
            _ = Interlocked.Exchange(ref _draining, 0);
        }

        return HasWork();
    }

    /// <summary>
    /// Applies a notification on the calling thread without queueing it, when the view applies changes immediately and nobody
    /// else is draining. The buffer's queue is skipped, so this costs no lock.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="version">The version the source published with the notification.</param>
    /// <returns><see langword="true"/> when the notification was handed to a drain owned by the caller.</returns>
    private bool TryApplyInline(CacheNotify<T> notification, long version)
    {
        if (!Volatile.Read(ref _runsInline) || Interlocked.CompareExchange(ref _draining, 1, 0) != 0)
        {
            return false;
        }

        // Retained notifications arrived earlier, so this one is queued behind them to keep the delivery order.
        if (HasWork())
        {
            _ = Buffer.Capture(notification, version);
        }
        else
        {
            Buffer.SetInline(notification, version);
        }

        if (RunOwned())
        {
            Drain();
        }

        return true;
    }

    /// <summary>Publishes a count change, tolerating a disposal that races with the publication.</summary>
    private void NotifyCountChanged()
    {
        if (!_propertyChanges.HasObservers)
        {
            return;
        }

        // Publishing inside the gate means Dispose waits for it, so nothing is raised after Dispose returns.
        if (!Gate.TryEnter())
        {
            return;
        }

        try
        {
            if (_propertyChanges.HasObservers)
            {
                _propertyChanges.OnNext(CountChangedArgs);
            }
        }
        catch (ObjectDisposedException) when (IsDisposed)
        {
            // The view was disposed while this drain was publishing, so nobody is listening any more.
        }
        finally
        {
            Gate.Exit();
        }
    }

    /// <summary>Retains a source notification and asks for a drain.</summary>
    /// <param name="notification">The source notification.</param>
    private void OnSourceNotification(CacheNotify<T> notification)
    {
        if (Buffer.Capture(notification, _source.Version))
        {
            Volatile.Read(ref _dispatcher)?.Notify();
        }
    }

    /// <summary>Retains a source notification together with the version the source published for it, and asks for a drain.</summary>
    /// <param name="versioned">The notification and its version.</param>
    private void OnVersionedNotification(VersionedNotification<T> versioned)
    {
        if (TryApplyInline(versioned.Notification, versioned.Version))
        {
            return;
        }

        if (Buffer.Capture(versioned.Notification, versioned.Version))
        {
            Volatile.Read(ref _dispatcher)?.Notify();
        }
    }

    /// <summary>Gets whether more work arrived while draining.</summary>
    /// <returns><see langword="true"/> when another drain pass is needed.</returns>
    private bool HasWork() =>
        Volatile.Read(ref _resetRequested) != 0 || _hasQueued?.Invoke() == true || Buffer.HasPending;

    /// <summary>Applies every queued change, and stops quietly when a read of the source fails because the source was disposed.</summary>
    /// <returns><see langword="true"/> when the sink may have changed.</returns>
    private bool DrainOrStop()
    {
        try
        {
            return DrainCore();
        }
        catch (ObjectDisposedException) when (_source.IsDisposed)
        {
            // The view keeps its last items. Nothing more can be read, so release the subscription and drop what is queued.
            Volatile.Write(ref _sourceGone, 1);
            Volatile.Read(ref _dispatcher)?.Dispose();
            _disposables.Dispose();
            Buffer.Dispose();
            return false;
        }
        catch (ObjectDisposedException) when (IsDisposed)
        {
            // Disposal closed the sink collections part way through this drain, so the rest of it is abandoned.
            return false;
        }
    }

    /// <summary>Applies every queued change.</summary>
    /// <returns><see langword="true"/> when the sink may have changed.</returns>
    private bool DrainCore()
    {
        if (_sink is not { } sink)
        {
            return false;
        }

        var changed = _applyQueued?.Invoke() == true;
        if (Interlocked.Exchange(ref _resetRequested, 0) != 0)
        {
            Buffer.Reset();
            sink.MirrorReset();
            changed = true;
        }

        while (!IsStopped && Buffer.ApplyNext(sink))
        {
            changed = true;
        }

        Buffer.VerifyAtHead(sink);
        return changed;
    }
}
