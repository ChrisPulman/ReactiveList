// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// Wraps a sharded source that publishes versioned notifications, forwards both streams and counts every subscription to either of them.
/// A hook can run right after a subscription is made, which lets a test write to the source in the gap before the subscriber is ready.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveQueryVersionedSource<T> : IReactiveSource<T>, IVersionedSnapshotSource<T>
    where T : notnull
{
    /// <summary>The longest a hook waits for the subscriber to handle the notification the hook caused.</summary>
    private const int DeliveryTimeoutSeconds = 10;

    /// <summary>The wrapped source.</summary>
    private readonly IReactiveSource<T> _inner;

    /// <summary>The versioned view of the wrapped source.</summary>
    private readonly IVersionedSnapshotSource<T> _versioned;

    /// <summary>The number of subscriptions made so far.</summary>
    private int _subscriptions;

    /// <summary>The number of subscriptions that were disposed.</summary>
    private int _disposedSubscriptions;

    /// <summary>The number of values the subscribers have handled.</summary>
    private int _delivered;

    /// <summary>Runs once, right after the next subscription was made.</summary>
    private Action? _afterSubscribe;

    /// <summary>Initializes a new instance of the <see cref="LiveQueryVersionedSource{T}"/> class.</summary>
    /// <param name="inner">The source to wrap, which must publish versioned notifications.</param>
    internal LiveQueryVersionedSource(IReactiveSource<T> inner)
    {
        _inner = inner;
        _versioned = (IVersionedSnapshotSource<T>)inner;
        Stream = Signal.Create<CacheNotify<T>>(SubscribePlain);
        VersionedStream = Signal.Create<VersionedNotification<T>>(SubscribeVersioned);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => _inner.CollectionChanged += value;
        remove => _inner.CollectionChanged -= value;
    }

    /// <inheritdoc/>
    public int Count => _inner.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => _inner.IsReadOnly;

    /// <inheritdoc/>
    public bool IsDisposed => _inner.IsDisposed;

    /// <inheritdoc/>
    public long Version => _inner.Version;

    /// <inheritdoc/>
    public IObservable<CacheNotify<T>> Stream { get; }

    /// <inheritdoc/>
    public IObservable<VersionedNotification<T>> VersionedStream { get; }

    /// <summary>Gets the number of subscriptions made so far, to either stream.</summary>
    internal int Subscriptions => Volatile.Read(ref _subscriptions);

    /// <summary>Gets the number of subscriptions that are still active.</summary>
    internal int ActiveSubscriptions => Volatile.Read(ref _subscriptions) - Volatile.Read(ref _disposedSubscriptions);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] ToArray() => _inner.ToArray();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] CopyVersioned(out long version) => _versioned.CopyVersioned(out version);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _inner.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _inner.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Sets what runs once, right after the next subscription was made.</summary>
    /// <param name="action">The action.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AfterNextSubscribe(Action action) => Volatile.Write(ref _afterSubscribe, action);

    /// <summary>Subscribes to the wrapped plain stream.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>The subscription.</returns>
    private IDisposable SubscribePlain(IObserver<CacheNotify<T>> observer)
    {
        _ = Interlocked.Increment(ref _subscriptions);
        return Wrap(_inner.Stream.Subscribe(new Tap<CacheNotify<T>>(observer, this)));
    }

    /// <summary>Subscribes to the wrapped versioned stream.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>The subscription.</returns>
    private IDisposable SubscribeVersioned(IObserver<VersionedNotification<T>> observer)
    {
        _ = Interlocked.Increment(ref _subscriptions);
        return Wrap(_versioned.VersionedStream.Subscribe(new Tap<VersionedNotification<T>>(observer, this)));
    }

    /// <summary>Counts the disposal of a subscription and runs the pending hook, then waits until the subscriber has handled what the hook caused.</summary>
    /// <param name="inner">The wrapped subscription.</param>
    /// <returns>The subscription that counts its disposal.</returns>
    private IDisposable Wrap(IDisposable inner)
    {
        if (Interlocked.Exchange(ref _afterSubscribe, null) is { } hook)
        {
            var before = Volatile.Read(ref _delivered);
            hook();
            _ = SpinWait.SpinUntil(() => Volatile.Read(ref _delivered) > before, TimeSpan.FromSeconds(DeliveryTimeoutSeconds));
        }

        return Scope.Create((inner, this), static state =>
        {
            state.inner.Dispose();
            _ = Interlocked.Increment(ref state.Item2._disposedSubscriptions);
        });
    }

    /// <summary>Forwards values to the subscriber and counts each value once the subscriber has handled it.</summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="inner">The subscriber.</param>
    /// <param name="owner">The wrapper that counts deliveries.</param>
    private sealed class Tap<TValue>(IObserver<TValue> inner, LiveQueryVersionedSource<T> owner) : IObserver<TValue>
    {
        /// <inheritdoc/>
        public void OnNext(TValue value)
        {
            inner.OnNext(value);
            _ = Interlocked.Increment(ref owner._delivered);
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => inner.OnError(error);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => inner.OnCompleted();
    }
}
