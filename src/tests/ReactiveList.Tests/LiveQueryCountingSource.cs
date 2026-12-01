// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Wraps a sharded list as an unordered source and counts how often its stream is subscribed.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveQueryCountingSource<T> : IReactiveSource<T>
    where T : notnull
{
    /// <summary>The wrapped list.</summary>
    private readonly QuaternaryList<T> _inner;

    /// <summary>The number of subscriptions to the stream so far.</summary>
    private int _subscriptions;

    /// <summary>The number of stream subscriptions that were disposed.</summary>
    private int _disposedSubscriptions;

    /// <summary>Initializes a new instance of the <see cref="LiveQueryCountingSource{T}"/> class.</summary>
    /// <param name="inner">The list to wrap.</param>
    internal LiveQueryCountingSource(QuaternaryList<T> inner)
    {
        _inner = inner;
        Stream = Signal.Create<CacheNotify<T>>(Subscribe);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => ((INotifyCollectionChanged)_inner).CollectionChanged += value;
        remove => ((INotifyCollectionChanged)_inner).CollectionChanged -= value;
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

    /// <summary>Gets the number of subscriptions to the stream so far.</summary>
    internal int Subscriptions => Volatile.Read(ref _subscriptions);

    /// <summary>Gets the number of stream subscriptions that are still active.</summary>
    internal int ActiveSubscriptions => Volatile.Read(ref _subscriptions) - Volatile.Read(ref _disposedSubscriptions);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] ToArray() => _inner.ToArray();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _inner.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _inner.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Subscribes to the wrapped stream and counts the subscription.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>The subscription.</returns>
    private IDisposable Subscribe(IObserver<CacheNotify<T>> observer)
    {
        _ = Interlocked.Increment(ref _subscriptions);
        var inner = _inner.Stream.Subscribe(observer);
        return Scope.Create((inner, this), static state =>
        {
            state.inner.Dispose();
            _ = Interlocked.Increment(ref state.Item2._disposedSubscriptions);
        });
    }
}
