// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An unordered source whose notifications, failure, completion and disposal are all driven by the test.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveQueryScriptedSource<T> : IReactiveSource<T>
    where T : notnull
{
    /// <summary>The items the source holds.</summary>
    private readonly List<T> _items;

    /// <summary>The stream the test publishes to.</summary>
    private readonly Signal<CacheNotify<T>> _stream = new();

    /// <summary>Initializes a new instance of the <see cref="LiveQueryScriptedSource{T}"/> class.</summary>
    /// <param name="items">The initial items.</param>
    internal LiveQueryScriptedSource(IEnumerable<T> items) => _items = new(items);

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc/>
    public int Count => _items.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => false;

    /// <inheritdoc/>
    public bool IsDisposed { get; private set; }

    /// <inheritdoc/>
    public long Version { get; private set; }

    /// <inheritdoc/>
    public IObservable<CacheNotify<T>> Stream => Signal.Create<CacheNotify<T>>(Subscribe);

    /// <summary>Gets or sets a value indicating whether subscribing to the stream marks the source disposed and throws.</summary>
    internal bool DisposeOnSubscribe { get; set; }

    /// <inheritdoc/>
    public T[] ToArray() => [.. _items];

    /// <inheritdoc/>
    public void Dispose()
    {
        IsDisposed = true;
        _stream.OnCompleted();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Adds an item and publishes the matching notification.</summary>
    /// <param name="item">The item.</param>
    internal void Add(T item)
    {
        _items.Add(item);
        Version++;
        _stream.OnNext(new(CacheAction.Added, item));
    }

    /// <summary>Publishes a notification without changing the items.</summary>
    /// <param name="notification">The notification.</param>
    internal void Emit(CacheNotify<T> notification)
    {
        Version++;
        _stream.OnNext(notification);
    }

    /// <summary>Fails the stream.</summary>
    /// <param name="error">The failure.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Fail(Exception error) => _stream.OnError(error);

    /// <summary>Completes the stream.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Complete() => _stream.OnCompleted();

    /// <summary>Subscribes an observer to the stream, or fails the way a source that was disposed meanwhile does.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>The subscription.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when <see cref="DisposeOnSubscribe"/> is set.</exception>
    private IDisposable Subscribe(IObserver<CacheNotify<T>> observer)
    {
        if (DisposeOnSubscribe)
        {
            IsDisposed = true;
            throw new ObjectDisposedException(nameof(LiveQueryScriptedSource<>));
        }

        return _stream.Subscribe(observer);
    }
}
