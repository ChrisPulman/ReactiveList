// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Wraps an ordered list and counts how often either of its streams is subscribed, forwarding its versioned snapshots as the list does.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveQueryVersionedList<T> : IReactiveList<T>, IVersionedSnapshotSource<T>
    where T : notnull
{
    /// <summary>The wrapped list.</summary>
    private readonly ReactiveList<T> _inner;

    /// <summary>The number of subscriptions to the stream so far.</summary>
    private int _subscriptions;

    /// <summary>The number of stream subscriptions that were disposed.</summary>
    private int _disposedSubscriptions;

    /// <summary>Initializes a new instance of the <see cref="LiveQueryVersionedList{T}"/> class.</summary>
    /// <param name="inner">The list to wrap.</param>
    internal LiveQueryVersionedList(ReactiveList<T> inner)
    {
        _inner = inner;
        Stream = Signal.Create<CacheNotify<T>>(Subscribe);
        VersionedStream = Signal.Create<VersionedNotification<T>>(SubscribeVersioned);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => ((INotifyCollectionChanged)_inner).CollectionChanged += value;
        remove => ((INotifyCollectionChanged)_inner).CollectionChanged -= value;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => ((INotifyPropertyChanged)_inner).PropertyChanged += value;
        remove => ((INotifyPropertyChanged)_inner).PropertyChanged -= value;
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

    /// <inheritdoc/>
    public IObservable<IEnumerable<T>> Added => _inner.Added;

    /// <inheritdoc/>
    public IObservable<IEnumerable<T>> Changed => _inner.Changed;

    /// <inheritdoc/>
    public IObservable<IEnumerable<T>> CurrentItems => _inner.CurrentItems;

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<T> Items => _inner.Items;

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<T> ItemsAdded => _inner.ItemsAdded;

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<T> ItemsChanged => _inner.ItemsChanged;

    /// <inheritdoc/>
    public ReadOnlyObservableCollection<T> ItemsRemoved => _inner.ItemsRemoved;

    /// <inheritdoc/>
    public IObservable<IEnumerable<T>> Removed => _inner.Removed;

    /// <inheritdoc/>
    bool IList.IsFixedSize => ((IList)_inner).IsFixedSize;

    /// <inheritdoc/>
    bool ICollection.IsSynchronized => ((ICollection)_inner).IsSynchronized;

    /// <inheritdoc/>
    object ICollection.SyncRoot => ((ICollection)_inner).SyncRoot;

    /// <summary>Gets the number of subscriptions to the stream so far.</summary>
    internal int Subscriptions => Volatile.Read(ref _subscriptions);

    /// <summary>Gets the number of stream subscriptions that are still active.</summary>
    internal int ActiveSubscriptions => Volatile.Read(ref _subscriptions) - Volatile.Read(ref _disposedSubscriptions);

    /// <inheritdoc/>
    public T this[int index]
    {
        get => _inner[index];
        set => _inner[index] = value;
    }

    /// <inheritdoc/>
    object? IList.this[int index]
    {
        get => ((IList)_inner)[index];
        set => ((IList)_inner)[index] = value;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] ToArray() => _inner.ToArray();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] CopyVersioned(out long version) => ((IVersionedSnapshotSource<T>)_inner).CopyVersioned(out version);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _inner.Dispose();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => _inner.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item) => _inner.Add(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddRange(IEnumerable<T> items) => _inner.AddRange(items);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear() => _inner.Clear();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item) => _inner.Contains(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(T[] array, int arrayIndex) => _inner.CopyTo(array, arrayIndex);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Edit(Action<IEditableList<T>> editAction) => _inner.Edit(editAction);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(T item) => _inner.IndexOf(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, T item) => _inner.Insert(index, item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InsertRange(int index, IEnumerable<T> items) => _inner.InsertRange(index, items);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Move(int oldIndex, int newIndex) => _inner.Move(oldIndex, newIndex);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(T item) => _inner.Remove(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Remove(IEnumerable<T> items) => _inner.Remove(items);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RemoveAt(int index) => _inner.RemoveAt(index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int RemoveMany(Func<T, bool> predicate) => _inner.RemoveMany(predicate);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RemoveRange(int index, int count) => _inner.RemoveRange(index, count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReplaceAll(IEnumerable<T> items) => _inner.ReplaceAll(items);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Update(T item, T newValue) => _inner.Update(item, newValue);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int IList.Add(object? value) => ((IList)_inner).Add(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool IList.Contains(object? value) => ((IList)_inner).Contains(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int IList.IndexOf(object? value) => ((IList)_inner).IndexOf(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList.Insert(int index, object? value) => ((IList)_inner).Insert(index, value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList.Remove(object? value) => ((IList)_inner).Remove(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_inner).CopyTo(array, index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Subscribes to the wrapped versioned stream and counts the subscription.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>The subscription.</returns>
    private IDisposable SubscribeVersioned(IObserver<VersionedNotification<T>> observer)
    {
        _ = Interlocked.Increment(ref _subscriptions);
        var inner = ((IVersionedSnapshotSource<T>)_inner).VersionedStream.Subscribe(observer);
        return Scope.Create((inner, this), static state =>
        {
            state.inner.Dispose();
            _ = Interlocked.Increment(ref state.Item2._disposedSubscriptions);
        });
    }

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
