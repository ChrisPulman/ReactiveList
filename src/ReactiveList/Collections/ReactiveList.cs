// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif
/// <summary>
/// Represents a thread-safe, observable list that provides reactive notifications for item additions, removals, and
/// changes.
/// </summary>
/// <typeparam name="T">The type of elements in the list. Must be non-nullable.</typeparam>
/// <remarks><see cref="ReactiveList{T}"/> combines the features of a standard list with reactive extensions, allowing consumers
/// to observe changes to the collection in real time. It implements standard collection interfaces and supports batch
/// operations, making it suitable for scenarios where both collection manipulation and change tracking are required.
/// The class raises collection and property change notifications, and exposes observables for added, removed, and
/// changed items. All public methods are thread-safe. This type is not read-only or fixed-size, and supports dynamic
/// modification.</remarks>
[Serializable]
[DebuggerDisplay("Count = {Count}")]
public class ReactiveList<T> : IReactiveList<T>
    where T : notnull
{
    /// <summary>The multiplier used when growing pooled buffers.</summary>
    private const int BufferGrowthFactor = 2;

    /// <summary>The property name used for indexed item notifications.</summary>
    private const string ItemArray = "Item[]";

    /// <summary>The smallest pooled buffer rented for bulk removals.</summary>
    private const int MinimumRemovalBufferSize = 16;

    /// <summary>The divisor used to estimate an initial bulk-removal buffer size.</summary>
    private const int RemovalBufferSizingDivisor = 4;

    /// <summary>The cached property-change arguments for count updates.</summary>
    private static readonly PropertyChangedEventArgs CountPropertyChangedEventArgs = new(nameof(Count));

    /// <summary>The cached property-change arguments for indexed item updates.</summary>
    private static readonly PropertyChangedEventArgs ItemArrayPropertyChangedEventArgs = new(ItemArray);

    /// <summary>The cached collection-reset event arguments.</summary>
    private static readonly NotifyCollectionChangedEventArgs ResetCollectionChangedEventArgs = new(NotifyCollectionChangedAction.Reset);

    /// <summary>The serialized list that stores the collection contents.</summary>
    private readonly List<T> _internalList = [];

    /// <summary>The synchronization primitive recreated lazily after deserialization.</summary>
    [NonSerialized]
    private Lock? _lock = new();

    /// <summary>The lazily created stream of added items.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _added;

    /// <summary>The lazily created stream of changed items.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _changed;

    /// <summary>The signal containing the latest collection snapshot.</summary>
    [NonSerialized]
    private BehaviorSignal<IEnumerable<T>>? _currentItems;

    /// <summary>The lazily created stream of removed items.</summary>
    [NonSerialized]
    private IObservable<IEnumerable<T>>? _removed;

    /// <summary>The public read-only observable view of all items.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _items;

    /// <summary>The public read-only observable view of recently added items.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _itemsAdded;

    /// <summary>The mutable collection backing <see cref="ItemsAdded"/>.</summary>
    [NonSerialized]
    private RangeObservableCollection? _itemsAddedCollection;

    /// <summary>The public read-only observable view of recently changed items.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _itemsChanged;

    /// <summary>The mutable collection backing <see cref="ItemsChanged"/>.</summary>
    [NonSerialized]
    private RangeObservableCollection? _itemsChangedCollection;

    /// <summary>The public read-only observable view of recently removed items.</summary>
    [NonSerialized]
    private ReadOnlyObservableCollection<T>? _itemsRemoved;

    /// <summary>The mutable collection backing <see cref="ItemsRemoved"/>.</summary>
    [NonSerialized]
    private RangeObservableCollection? _itemsRemovedCollection;

    /// <summary>The mutable observable collection mirroring the serialized list.</summary>
    [NonSerialized]
    private RangeObservableCollection? _observableItems;

    /// <summary>The signal pipeline that publishes cache notifications.</summary>
    [NonSerialized]
    private Signal<CacheNotify<T>>? _streamPipeline;

    /// <summary>Indicates whether this list has been disposed.</summary>
    [NonSerialized]
    private bool _disposed;

    /// <summary>The monotonically increasing collection version.</summary>
    [NonSerialized]
    private long _version;

    /// <summary>Initializes a new instance of the <see cref="ReactiveList{T}"/> class.</summary>
    public ReactiveList() => InitializeNonSerializedFields();

    /// <summary>Initializes a new instance of the <see cref="ReactiveList{T}"/> class.</summary>
    /// <param name="items">The items.</param>
    public ReactiveList(IEnumerable<T> items)
    {
        var itemArray = (items as T[]) ?? [.. items];
        if (itemArray.Length > 0)
        {
            _internalList.AddRange(itemArray);
        }

        InitializeNonSerializedFields();
        if (itemArray.Length == 0)
        {
            return;
        }

        _currentItems!.OnNext(_internalList);
    }

    /// <summary>Initializes a new instance of the <see cref="ReactiveList{T}"/> class.</summary>
    /// <param name="item">The item.</param>
    public ReactiveList(T item)
    {
        _internalList.Add(item);
        InitializeNonSerializedFields();
        _currentItems!.OnNext(_internalList);
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Defines the bulk-removal contract used by the observable collection helper.</summary>
    private interface IRangeRemovable
    {
        /// <summary>Removes a contiguous range of items.</summary>
        /// <param name="index">The index of the first item to remove.</param>
        /// <param name="count">The number of items to remove.</param>
        void RemoveRange(int index, int count);
    }

    /// <summary>Gets the added during the last change as an Observable.</summary>
    /// <value>The added.</value>
    public IObservable<IEnumerable<T>> Added => _added ??= Stream
        .Keep(static n => n.Action is CacheAction.Added or CacheAction.BatchAdded)
        .Map(GetItemsFromNotification);

    /// <summary>Gets the changed during the last change as an Observable.</summary>
    /// <value>The changed.</value>
    public IObservable<IEnumerable<T>> Changed => _changed ??= Stream.Map(GetItemsFromNotification);

    /// <summary>Gets the current items during the last change as an Observable.</summary>
    /// <value>
    /// The current items.
    /// </value>
    public IObservable<IEnumerable<T>> CurrentItems => _currentItems!;

    /// <summary>Gets the removed items during the last change as an Observable.</summary>
    /// <value>The removed.</value>
    public IObservable<IEnumerable<T>> Removed => _removed ??= Stream
        .Keep(static n => n.Action is CacheAction.Removed or CacheAction.BatchRemoved or CacheAction.Cleared)
        .Map(GetItemsFromNotification);

    /// <inheritdoc/>
    public int Count => _internalList.Count;

    /// <inheritdoc/>
    public bool IsDisposed => _disposed;

    /// <inheritdoc/>
    public bool IsFixedSize => false;

    /// <inheritdoc/>
    public bool IsReadOnly => false;

    /// <inheritdoc/>
    public bool IsSynchronized => false;

    /// <summary>Gets the items.</summary>
    /// <value>The items.</value>
    public ReadOnlyObservableCollection<T> Items => _items ??= new(_observableItems!);

    /// <summary>Gets the items added during the last change.</summary>
    /// <value>The items added.</value>
    public ReadOnlyObservableCollection<T> ItemsAdded => _itemsAdded ??= new(_itemsAddedCollection!);

    /// <summary>Gets the items changed during the last change.</summary>
    /// <value>The items changed.</value>
    public ReadOnlyObservableCollection<T> ItemsChanged => _itemsChanged ??= new(_itemsChangedCollection!);

    /// <summary>Gets the items removed during the last change.</summary>
    /// <value>The items removed.</value>
    public ReadOnlyObservableCollection<T> ItemsRemoved => _itemsRemoved ??= new(_itemsRemovedCollection!);

    /// <summary>Gets an observable sequence that emits cache change notifications as they occur.</summary>
    /// <remarks>
    /// This is the primary observable for change notifications. It provides all change information
    /// including single item changes and batch operations. The Stream uses a channel-based pipeline
    /// for efficient, low-allocation event delivery.
    /// </remarks>
    public IObservable<CacheNotify<T>> Stream => _streamPipeline!.AsObservable();

    /// <summary>Gets the current version number of the collection, which is incremented on each modification.</summary>
    /// <remarks>
    /// This property can be used for efficient change detection without acquiring locks.
    /// The version is incremented atomically using <see cref="Interlocked.Increment(ref long)"/>.
    /// </remarks>
    public long Version => Interlocked.Read(ref _version);

    /// <inheritdoc/>
    public object SyncRoot => this;

    /// <summary>Gets the stable synchronization primitive, creating it once when deserialization left it unset.</summary>
    private Lock SynchronizationLock => LazyInitializer.EnsureInitialized(ref _lock)!;

    /// <inheritdoc/>
    object? IList.this[int index]
    {
        get => _internalList[index];
        set => SetItem(index, (T)value!);
    }

    /// <inheritdoc/>
    public T this[int index]
    {
        get => _internalList[index];
        set => SetItem(index, value);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item)
    {
        lock (SynchronizationLock)
        {
            _internalList.Add(item);
            _observableItems!.Add(item);
            NotifyAdded(item);
        }
    }

    /// <inheritdoc/>
    public int Add(object? value)
    {
        Add((T)value!);
        return Count - 1;
    }

    /// <summary>Creates a snapshot of current items as an array.</summary>
    /// <returns>An array containing all current items.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] ToArray()
    {
        lock (SynchronizationLock)
        {
            return [.. _internalList];
        }
    }

    /// <summary>Adds a range of items from a <see cref="ReadOnlySpan{T}"/>.</summary>
    /// <param name="items">The items to add.</param>
    public void AddRange(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return;
        }

        var itemArray = items.ToArray();
        lock (SynchronizationLock)
        {
            var requiredCapacity = _internalList.Count + itemArray.Length;
            if (_internalList.Capacity < requiredCapacity)
            {
                _internalList.Capacity = requiredCapacity;
            }

            _internalList.AddRange(itemArray);
            _observableItems!.AddRange(itemArray);
            NotifyAddedRange(itemArray);
        }
    }

    /// <inheritdoc/>
    public void AddRange(IEnumerable<T> items)
    {
        var itemArray = (items as T[]) ?? [.. items];
        if (itemArray.Length == 0)
        {
            return;
        }

        lock (SynchronizationLock)
        {
#if NET6_0_OR_GREATER
            // Use AddRange with capacity hint for List
            _ = _internalList.EnsureCapacity(_internalList.Count + itemArray.Length);
#endif
            _internalList.AddRange(itemArray);
            _observableItems!.AddRange(itemArray);

            NotifyAddedRange(itemArray);
        }
    }

    /// <summary>Copies items to the specified span.</summary>
    /// <param name="destination">The destination span.</param>
    /// <exception cref="ArgumentException">Thrown when destination is too small.</exception>
    public void CopyTo(Span<T> destination)
    {
        lock (SynchronizationLock)
        {
            if (destination.Length < _internalList.Count)
            {
                throw new ArgumentException("Destination span is too small.", nameof(destination));
            }

#if NET6_0_OR_GREATER
            CollectionsMarshal.AsSpan(_internalList).CopyTo(destination);
#else
            for (var i = 0; i < _internalList.Count; i++)
            {
                destination[i] = _internalList[i];
            }
#endif
        }
    }

    /// <inheritdoc/>
    public void CopyTo(T[] array, int arrayIndex)
    {
        lock (SynchronizationLock)
        {
#if NET6_0_OR_GREATER
            CollectionsMarshal.AsSpan(_internalList).CopyTo(array.AsSpan(arrayIndex));
#else
            _internalList.CopyTo(array, arrayIndex);
#endif
        }
    }

    /// <inheritdoc/>
    public void CopyTo(Array array, int index)
    {
        ThrowHelper.ThrowIfNull(array);

        if (array.Rank != 1)
        {
            throw new ArgumentException("Only single dimensional arrays are supported for the requested action.", nameof(array));
        }

        if (array.GetLowerBound(0) != 0)
        {
            throw new ArgumentException("The lower bound of target array must be zero.", nameof(array));
        }

#if NET8_0_OR_GREATER
        ArgumentOutOfRangeException.ThrowIfNegative(index);
#else
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index), "Index is less than zero.");
        }
#endif

        if (array.Length - index < Count)
        {
            throw new ArgumentException("The number of elements in the source collection is greater than the available space from index to the end of the destination array.", nameof(array));
        }

        if (array is T[] tArray)
        {
            CopyTo(tArray, index);
        }
        else if (array is object[] objects)
        {
            try
            {
                lock (SynchronizationLock)
                {
                    foreach (var item in _internalList)
                    {
                        objects[index] = item;
                        index++;
                    }
                }
            }
            catch (ArrayTypeMismatchException)
            {
                throw new ArgumentException("Invalid array type.");
            }
        }
    }

    /// <summary>Gets a read-only span over the internal list for zero-copy access.</summary>
    /// <returns>A read-only span over the internal items.</returns>
    /// <remarks>
    /// WARNING: This method does not acquire a lock. The caller must ensure thread safety.
    /// The returned span is only valid while no modifications are made to the list.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<T> AsSpan() =>
#if NET6_0_OR_GREATER
        CollectionsMarshal.AsSpan(_internalList);
#else
        new([.. _internalList]);
#endif

    /// <summary>Gets a memory region over the internal list for async operations.</summary>
    /// <returns>A read-only memory region over the internal items.</returns>
    /// <remarks>
    /// WARNING: This method does not acquire a lock. The caller must ensure thread safety.
    /// The returned memory is only valid while no modifications are made to the list.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlyMemory<T> AsMemory() => _internalList.ToArray().AsMemory();

    /// <summary>Clears all items from the list without releasing the internal array capacity.</summary>
    /// <remarks>
    /// This method is more efficient than Clear() when you plan to add items back to the list,
    /// as it avoids the overhead of reallocating the internal array. The capacity is preserved.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ClearWithoutDeallocation() => ClearWithoutDeallocation(notifyChange: true);

    /// <summary>Clears all items from the list without releasing the internal array capacity.</summary>
    /// <param name="notifyChange">Whether to emit change notifications.</param>
    public void ClearWithoutDeallocation(bool notifyChange)
    {
        lock (SynchronizationLock)
        {
            if (_internalList.Count == 0)
            {
                if (notifyChange)
                {
                    ClearHistory();
                }

                return;
            }

            var clearedItems = notifyChange ? [.. _internalList] : Array.Empty<T>();
            var capacity = _internalList.Capacity;

            _internalList.Clear();
            _observableItems!.Clear();

            // Restore capacity to avoid reallocation on next add
            _internalList.Capacity = capacity;

            if (notifyChange)
            {
                NotifyCleared(clearedItems);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void ICollection<T>.Clear() => ((IList)this).Clear();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList.Clear() => Clear();

    /// <inheritdoc/>
    public void Clear()
    {
        lock (SynchronizationLock)
        {
            if (_internalList.Count == 0)
            {
                ClearHistory();
                return;
            }

            var clearedItems = _internalList.ToArray();
            _internalList.Clear();
            _observableItems!.Clear();
            NotifyCleared(clearedItems);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item)
    {
        lock (SynchronizationLock)
        {
            return _internalList.Contains(item);
        }
    }

    /// <inheritdoc/>
    public bool Contains(object? value) => IsCompatibleObject(value) && Contains((T)value!);

    /// <summary>Executes a batch edit operation on the list.</summary>
    /// <param name="editAction">The action to perform on the internal list.</param>
    public void Edit(Action<IEditableList<T>> editAction)
    {
        ThrowHelper.ThrowIfNull(editAction);

        lock (SynchronizationLock)
        {
            var snapshot = _internalList.ToArray();
            var wrapper = new EditableListWrapper<T>(_internalList);
            editAction(wrapper);

            _observableItems!.ReplaceAll(_internalList);

            var added = GetMultisetDifference(_internalList, snapshot);
            var removed = GetMultisetDifference(snapshot, _internalList);

            if (added.Length > 0)
            {
                NotifyAddedRange(added, notifyINPC: false);
            }

            if (removed.Length > 0)
            {
                NotifyRemovedRange(removed, notifyINPC: false);
            }

            OnPropertyChanged(nameof(Count));
            OnPropertyChanged(ItemArray);
        }
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        lock (SynchronizationLock)
        {
            return ((IEnumerable<T>)_internalList.ToArray()).GetEnumerator();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(T item)
    {
        lock (SynchronizationLock)
        {
            return _internalList.IndexOf(item);
        }
    }

    /// <inheritdoc/>
    public int IndexOf(object? value) => IsCompatibleObject(value) ? IndexOf((T)value!) : -1;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, T item)
    {
        lock (SynchronizationLock)
        {
            _internalList.Insert(index, item);
            _observableItems?.Insert(index, item);
            NotifyAdded(item, index);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, object? value) => Insert(index, (T)value!);

    /// <summary>Inserts the range.</summary>
    /// <param name="index">The index.</param>
    /// <param name="items">The items.</param>
    public void InsertRange(int index, IEnumerable<T> items)
    {
        var itemArray = (items as T[]) ?? [.. items];
        if (itemArray.Length == 0)
        {
            return;
        }

        lock (SynchronizationLock)
        {
            _internalList.InsertRange(index, itemArray);
            _observableItems?.InsertRange(index, itemArray);

            NotifyAddedRange(itemArray, index);
        }
    }

    /// <summary>Moves an item from one index to another.</summary>
    /// <param name="oldIndex">The current index of the item.</param>
    /// <param name="newIndex">The new index for the item.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <c>oldIndex &lt; 0 || oldIndex &gt;= Count</c>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Move(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= Count)
        {
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        }

        if (newIndex < 0 || newIndex >= Count)
        {
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        }

        if (oldIndex == newIndex)
        {
            return;
        }

        lock (SynchronizationLock)
        {
            var item = _internalList[oldIndex];
            _internalList.RemoveAt(oldIndex);
            _internalList.Insert(newIndex, item);
            _observableItems!.Move(oldIndex, newIndex);
            NotifyChangedSingle(item, ChangeReason.Move, newIndex, oldIndex);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(T item)
    {
        lock (SynchronizationLock)
        {
            var index = _internalList.IndexOf(item);
            if (index < 0)
            {
                return false;
            }

            _internalList.RemoveAt(index);
            _observableItems!.RemoveAt(index);
            NotifyRemoved(item, index);
            return true;
        }
    }

    /// <inheritdoc/>
    public void Remove(IEnumerable<T> items)
    {
        var itemArray = (items as T[]) ?? [.. items];
        if (itemArray.Length == 0)
        {
            return;
        }

        lock (SynchronizationLock)
        {
            var removed = new List<T>();
            foreach (var item in itemArray)
            {
                var index = _internalList.IndexOf(item);
                if (index < 0)
                {
                    continue;
                }

                _internalList.RemoveAt(index);
                removed.Add(item);
            }

            if (removed.Count > 0)
            {
                _observableItems!.ReplaceAll(_internalList);
                NotifyRemovedRange([.. removed]);
            }
        }
    }

    /// <inheritdoc/>
    public void Remove(object? value)
    {
        if (!IsCompatibleObject(value))
        {
            return;
        }

        _ = Remove((T)value!);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int RemoveMany(Func<T, bool> predicate)
    {
        ThrowHelper.ThrowIfNull(predicate);

        lock (SynchronizationLock)
        {
            if (_internalList.Count == 0)
            {
                return 0;
            }

            var removedBuffer = ArrayPool<T>.Shared.Rent(
                Math.Max(MinimumRemovalBufferSize, _internalList.Count / RemovalBufferSizingDivisor));
            var removedCount = 0;

            try
            {
                // Iterate in reverse to avoid index shifting issues
                for (var i = _internalList.Count - 1; i >= 0; i--)
                {
                    var item = _internalList[i];
                    if (!predicate(item))
                    {
                        continue;
                    }

                    _internalList.RemoveAt(i);

                    // Grow buffer if needed
                    if (removedCount >= removedBuffer.Length)
                    {
                        var newBuffer = ArrayPool<T>.Shared.Rent(removedBuffer.Length * BufferGrowthFactor);
                        Array.Copy(removedBuffer, newBuffer, removedCount);
                        ArrayPool<T>.Shared.Return(
                            removedBuffer,
                            clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
                        removedBuffer = newBuffer;
                    }

                    removedBuffer[removedCount] = item;
                    removedCount++;
                }

                if (removedCount > 0)
                {
                    _observableItems!.ReplaceAll(_internalList);

                    // Reverse in-place to maintain original order
                    Array.Reverse(removedBuffer, 0, removedCount);
                    var removedItems = new T[removedCount];
                    Array.Copy(removedBuffer, removedItems, removedCount);
                    NotifyRemovedRange(removedItems);
                }

                return removedCount;
            }
            finally
            {
                ArrayPool<T>.Shared.Return(
                    removedBuffer,
                    clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList<T>.RemoveAt(int index) => ((IList)this).RemoveAt(index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList.RemoveAt(int index) => RemoveAt(index);

    /// <inheritdoc/>
    public void RemoveAt(int index)
    {
        lock (SynchronizationLock)
        {
            if (index < 0 || index >= _internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var item = _internalList[index];
            _internalList.RemoveAt(index);
            _observableItems!.RemoveAt(index);
            NotifyRemoved(item, index);
        }
    }

    /// <inheritdoc/>
    public void RemoveRange(int index, int count)
    {
        if (count == 0)
        {
            return;
        }

        lock (SynchronizationLock)
        {
            if (index < 0 || index >= _internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            if (index + count > _internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

#if NET6_0_OR_GREATER
            var removed = new T[count];
            _internalList.CopyTo(index, removed, 0, count);
            _internalList.RemoveRange(index, count);
            _observableItems!.RemoveRange(index, count);
#else
            var removed = new T[count];
            for (var i = 0; i < count; i++)
            {
                removed[i] = _internalList[index];
                _internalList.RemoveAt(index);
                _observableItems!.RemoveAt(index);
            }
#endif

            NotifyRemovedRange(removed);
        }
    }

    /// <inheritdoc/>
    public void ReplaceAll(IEnumerable<T> items)
    {
        var itemArray = (items as T[]) ?? [.. items];

        lock (SynchronizationLock)
        {
            var oldItems = _internalList.ToArray();
            _internalList.Clear();

#if NET6_0_OR_GREATER
            _ = _internalList.EnsureCapacity(itemArray.Length);
#endif
            _internalList.AddRange(itemArray);
            _observableItems!.ReplaceAll(itemArray);

            _ = Interlocked.Increment(ref _version);

            TrackReplacement(oldItems, itemArray);

            OnPropertyChanged(nameof(Count));
            OnPropertyChanged(ItemArray);
        }
    }

    /// <summary>Subscribes the specified observer to the CurrentItems.</summary>
    /// <param name="observer">The observer.</param>
    /// <returns>An IDisposable to release the subscription.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IDisposable Subscribe(IObserver<IEnumerable<T>> observer) => _currentItems!.Subscribe(observer);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Update(T item, T newValue)
    {
        lock (SynchronizationLock)
        {
            var index = _internalList.IndexOf(item);
            if (index >= 0)
            {
                var oldValue = _internalList[index];
                _internalList[index] = newValue;
                _observableItems![index] = newValue;
                NotifyChangedSingle(newValue, ChangeReason.Update, index, index, previous: oldValue);
            }
        }
    }

    /// <summary>Disposes the specified disposables.</summary>
    /// <param name="disposing">if set to <c>true</c> [disposing].</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _disposed = true;
        _currentItems?.Dispose();
        _streamPipeline?.OnCompleted();
        _streamPipeline?.Dispose();
    }

    /// <summary>Raises a PropertyChanged event (per <see cref="INotifyPropertyChanged" />).</summary>
    /// <param name="propertyName">Name of the property.</param>
    protected virtual void OnPropertyChanged(string propertyName)
    {
        var args = propertyName switch
        {
            nameof(Count) => CountPropertyChangedEventArgs,
            ItemArray => ItemArrayPropertyChangedEventArgs,
            _ => new PropertyChangedEventArgs(propertyName)
        };

        PropertyChanged?.Invoke(this, args);
    }

    /// <summary>Determines whether the specified object is compatible with the generic type parameter T.</summary>
    /// <param name="value">The object to test for compatibility with type T. May be null.</param>
    /// <returns>true if the object is of type T, or if both the object and the default value of T are null; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsCompatibleObject(object? value) =>
        (value is T) || (value is null && default(T) is null);

    /// <summary>Replaces all items in the specified observable collection with the elements from the provided array.</summary>
    /// <param name="target">The observable collection to update. All existing items in this collection will be removed and replaced.</param>
    /// <param name="items">The array of items to add to the collection. The collection will contain these items after the operation
    /// completes.</param>
    /// <remarks>The method clears the target collection before adding the new items. The order of items in
    /// the collection will match the order in the provided array.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UpdateTrackingCollection(RangeObservableCollection target, T[] items) => target.ReplaceAll(items);

    /// <summary>Creates data for the CreateBatch operation.</summary>
    /// <param name="items">The items value.</param>
    /// <returns>A pooled batch wrapping a copy of the specified items.</returns>
    private static PooledBatch<T> CreateBatch(T[] items)
    {
        var batchItems = new T[items.Length];
        Array.Copy(items, batchItems, items.Length);
        return new(batchItems, items.Length, ReturnToPool: false);
    }

    /// <summary>Gets data for the GetMultisetDifference operation.</summary>
    /// <param name="source">The source value.</param>
    /// <param name="subtract">The subtract value.</param>
    /// <returns>The source items after removing matching occurrences from the subtract list.</returns>
    private static T[] GetMultisetDifference(IReadOnlyList<T> source, IReadOnlyList<T> subtract)
    {
        if (source.Count == 0)
        {
            return [];
        }

        var counts = new Dictionary<T, int>(subtract.Count);
        for (var i = 0; i < subtract.Count; i++)
        {
            var item = subtract[i];
            _ = counts.TryGetValue(item, out var count);
            counts[item] = count + 1;
        }

        List<T>? difference = null;
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            if (counts.TryGetValue(item, out var count) && count > 0)
            {
                counts[item] = count - 1;
                continue;
            }

            difference ??= [];
            difference.Add(item);
        }

        return difference is null ? [] : [.. difference];
    }

    /// <summary>Extracts items from a cache notification.</summary>
    /// <param name="notification">The cache notification.</param>
    /// <returns>The items from the notification.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T[] GetItemsFromNotification(CacheNotify<T> notification)
    {
        if (notification.Batch is not null)
        {
            // Return a copy to avoid issues with pooled array disposal
            var batch = notification.Batch;
            var result = new T[batch.Count];
            Array.Copy(batch.Items, result, batch.Count);
            return result;
        }

        return notification.Item is not null ? [notification.Item] : [];
    }

    /// <summary>Updates change tracking and observers after replacing the complete list contents.</summary>
    /// <param name="oldItems">The items that were replaced.</param>
    /// <param name="newItems">The replacement items.</param>
    private void TrackReplacement(T[] oldItems, T[] newItems)
    {
        // ReplaceAll semantics expose the new items as added and the old items as both removed and changed.
        UpdateTrackingCollection(_itemsAddedCollection!, newItems);
        UpdateTrackingCollection(_itemsRemovedCollection!, oldItems);
        UpdateTrackingCollection(_itemsChangedCollection!, oldItems);
        _currentItems!.OnNext(_internalList);

        var hasObservers = _streamPipeline?.HasObservers == true;
        EmitReplacementBatchIfObserved(CacheAction.BatchRemoved, oldItems, hasObservers);
        EmitReplacementBatchIfObserved(CacheAction.BatchAdded, newItems, hasObservers);

        if (oldItems.Length == 0 && newItems.Length == 0)
        {
            return;
        }

        RaiseCollectionReset();
    }

    /// <summary>Emits a replacement batch when the stream has observers and the batch contains items.</summary>
    /// <param name="action">The batch action.</param>
    /// <param name="items">The batch items.</param>
    /// <param name="hasObservers">Whether the stream has observers.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitReplacementBatchIfObserved(CacheAction action, T[] items, bool hasObservers)
    {
        if (!hasObservers || items.Length == 0)
        {
            return;
        }

        EmitObservedStreamBatch(action, items);
    }

    /// <summary>Sets data for the SetItem operation.</summary>
    /// <param name="index">The index value.</param>
    /// <param name="value">The new value.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <c>index &lt; 0 || index &gt;= _internalList.Count</c>.</exception>
    private void SetItem(int index, T value)
    {
        lock (SynchronizationLock)
        {
            if (index < 0 || index >= _internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var oldValue = _internalList[index];
            _internalList[index] = value;
            _observableItems![index] = value;
            NotifyChangedSingle(value, ChangeReason.Update, index, index, previous: oldValue);
        }
    }

    /// <summary>Handles post-deserialization processing to restore the object's state after deserialization is complete.</summary>
    /// <param name="context">The streaming context for the deserialization operation. Provides contextual information about the source or
    /// destination of the serialization stream.</param>
    /// <remarks>This method is automatically invoked by the deserialization infrastructure after the object
    /// has been deserialized. It is used to reinitialize fields or properties that are not serialized.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [OnDeserialized]
    private void OnDeserialized(StreamingContext context) => InitializeNonSerializedFields();

    /// <summary>Initializes fields that are not serialized during deserialization or object construction.</summary>
    /// <remarks>Call this method after deserialization to ensure that all non-serialized fields are properly
    /// initialized and the object is in a valid state. This method is intended for internal use and should not be
    /// called directly in normal application code.</remarks>
    private void InitializeNonSerializedFields()
    {
        _ = SynchronizationLock;
        _disposed = false;
        _observableItems = new(_internalList);
        _itemsAddedCollection = [];
        _itemsChangedCollection = [];
        _itemsRemovedCollection = [];
        _items = null;
        _itemsAdded = null;
        _itemsChanged = null;
        _itemsRemoved = null;
        _currentItems = new([]);
        _streamPipeline = new();
        _added = null;
        _removed = null;
        _changed = null;

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Raises collectionreset notifications.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RaiseCollectionReset() => CollectionChanged?.Invoke(this, ResetCollectionChangedEventArgs);

    /// <summary>Raises collectionadded notifications.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="index">The index value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RaiseCollectionAdded(T item, int index) =>
        CollectionChanged?.Invoke(
            this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, index));

    /// <summary>Raises collectionremoved notifications.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="index">The index value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RaiseCollectionRemoved(T item, int index) =>
        CollectionChanged?.Invoke(
            this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item, index));

    /// <summary>Raises collectionchanged notifications.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="previous">The previous value.</param>
    /// <param name="index">The index value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RaiseCollectionChanged(T item, T? previous, int index) =>
        CollectionChanged?.Invoke(
            this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, previous, index));

    /// <summary>Raises collectionmoved notifications.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="currentIndex">The currentIndex value.</param>
    /// <param name="previousIndex">The previousIndex value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RaiseCollectionMoved(T item, int currentIndex, int previousIndex) =>
        CollectionChanged?.Invoke(
            this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, item, currentIndex, previousIndex));

    /// <summary>Performs the TrackAdded operation.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="index">The index value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TrackAdded(T item, int index)
    {
        _itemsAddedCollection!.ReplaceWithSingle(item);
        _itemsRemovedCollection!.Clear();
        _itemsChangedCollection!.ReplaceWithSingle(item);
        _currentItems!.OnNext(_internalList);
        RaiseCollectionAdded(item, index);
    }

    /// <summary>Performs the TrackAddedRange operation.</summary>
    /// <param name="items">The items value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TrackAddedRange(T[] items)
    {
        UpdateTrackingCollection(_itemsAddedCollection!, items);
        _itemsRemovedCollection!.Clear();
        UpdateTrackingCollection(_itemsChangedCollection!, items);
        _currentItems!.OnNext(_internalList);
        RaiseCollectionReset();
    }

    /// <summary>Performs the TrackRemoved operation.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="index">The index value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TrackRemoved(T item, int index)
    {
        _itemsRemovedCollection!.ReplaceWithSingle(item);
        _itemsAddedCollection!.Clear();
        _itemsChangedCollection!.ReplaceWithSingle(item);
        _currentItems!.OnNext(_internalList);
        RaiseCollectionRemoved(item, index);
    }

    /// <summary>Performs the TrackRemovedRange operation.</summary>
    /// <param name="items">The items value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TrackRemovedRange(T[] items)
    {
        UpdateTrackingCollection(_itemsRemovedCollection!, items);
        _itemsAddedCollection!.Clear();
        UpdateTrackingCollection(_itemsChangedCollection!, items);
        _currentItems!.OnNext(_internalList);
        RaiseCollectionReset();
    }

    /// <summary>Performs the TrackChanged operation.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="action">The action value.</param>
    /// <param name="currentIndex">The currentIndex value.</param>
    /// <param name="previousIndex">The previousIndex value.</param>
    /// <param name="previous">The previous value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TrackChanged(T item, CacheAction action, int currentIndex, int previousIndex, T? previous)
    {
        _itemsChangedCollection!.ReplaceWithSingle(item);
        _currentItems!.OnNext(_internalList);
        if (action == CacheAction.Moved)
        {
            RaiseCollectionMoved(item, currentIndex, previousIndex);
        }
        else
        {
            RaiseCollectionChanged(item, previous, currentIndex);
        }
    }

    /// <summary>Notifies subscribers that an item has been added to the collection and raises the appropriate collection changed event.</summary>
    /// <param name="item">The item that was added to the collection.</param>
    /// <param name="index">The zero-based index at which the item was added, or -1 to indicate the item was added at the end of the
    /// collection.</param>
    /// <param name="notifyINPC">True to notify INotifyPropertyChanged subscribers; otherwise, false.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NotifyAdded(T item, int index = -1, bool notifyINPC = true)
    {
        _ = Interlocked.Increment(ref _version);
        var startIndex = index >= 0 ? index : _internalList.Count - 1;
        TrackAdded(item, startIndex);
        EmitStream(CacheAction.Added, item, currentIndex: startIndex);

        if (!notifyINPC)
        {
            return;
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Notifies observers that a range of items has been added to the collection and updates tracking collections accordingly.</summary>
    /// <param name="items">The array of items that were added to the collection. Cannot be null.</param>
    /// <param name="index">The zero-based index at which the items were added, or -1 if the index is not specified.</param>
    /// <param name="notifyINPC">True to notify INotifyPropertyChanged subscribers; otherwise, false.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NotifyAddedRange(T[] items, int index = -1, bool notifyINPC = true)
    {
        _ = Interlocked.Increment(ref _version);
        var startIndex = index >= 0 ? index : _internalList.Count - items.Length;
        TrackAddedRange(items);
        if (_streamPipeline?.HasObservers == true)
        {
            EmitObservedStreamBatch(CacheAction.BatchAdded, items, startIndex);
        }

        if (!notifyINPC)
        {
            return;
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Notifies subscribers that an item has been removed from the collection at the specified index.</summary>
    /// <param name="item">The item that was removed from the collection.</param>
    /// <param name="index">The zero-based index at which the item was removed.</param>
    /// <param name="notifyINPC">True to notify INotifyPropertyChanged subscribers; otherwise, false.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NotifyRemoved(T item, int index, bool notifyINPC = true)
    {
        _ = Interlocked.Increment(ref _version);
        TrackRemoved(item, index);
        EmitStream(CacheAction.Removed, item, currentIndex: index);

        if (!notifyINPC)
        {
            return;
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Notifies observers that a range of items has been removed from the collection.</summary>
    /// <param name="items">The array of items that were removed from the collection. Cannot be null.</param>
    /// <param name="notifyINPC">True to notify INotifyPropertyChanged subscribers; otherwise, false.</param>
    /// <remarks>This method updates internal tracking collections and raises collection change notifications
    /// to observers. It should be called after items have been removed to ensure that all observers receive the
    /// appropriate notifications.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NotifyRemovedRange(T[] items, bool notifyINPC = true)
    {
        _ = Interlocked.Increment(ref _version);
        TrackRemovedRange(items);
        if (_streamPipeline?.HasObservers == true)
        {
            EmitObservedStreamBatch(CacheAction.BatchRemoved, items);
        }

        if (!notifyINPC)
        {
            return;
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Notifies subscribers that the collection has been cleared and provides the items that were removed.</summary>
    /// <param name="clearedItems">An array containing the items that were removed from the collection when it was cleared. Cannot be null.</param>
    /// <param name="notifyINPC">True to notify INotifyPropertyChanged subscribers; otherwise, false.</param>
    /// <remarks>This method raises collection change notifications and updates internal tracking collections
    /// to reflect the cleared state. It should be called after the collection is cleared to ensure that observers
    /// receive accurate updates.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NotifyCleared(T[] clearedItems, bool notifyINPC = true)
    {
        _ = Interlocked.Increment(ref _version);
        TrackRemovedRange(clearedItems);
        if (_streamPipeline?.HasObservers == true)
        {
            if (clearedItems.Length > 0)
            {
                EmitObservedStreamBatch(CacheAction.Cleared, clearedItems);
            }
            else
            {
                EmitStream(CacheAction.Cleared, default);
            }
        }

        if (!notifyINPC)
        {
            return;
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Notifies observers that a single item has changed by updating the change collection and publishing the change event.</summary>
    /// <param name="item">The item that has changed and should be reported to observers.</param>
    /// <param name="reason">The reason for the change. Defaults to Refresh.</param>
    /// <param name="currentIndex">The current index, if applicable.</param>
    /// <param name="previousIndex">The previous index, if applicable (for moves).</param>
    /// <param name="previous">The previous item value (for update operations), or default if not applicable.</param>
    /// <remarks>This method is intended for scenarios where only one item has changed and should be
    /// communicated as such to subscribers. It clears any previous change notifications before reporting the new
    /// change.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NotifyChangedSingle(T item, ChangeReason reason = ChangeReason.Refresh, int currentIndex = -1, int previousIndex = -1, T? previous = default)
    {
        _ = Interlocked.Increment(ref _version);
        var cacheAction = reason switch
        {
            ChangeReason.Update => CacheAction.Updated,
            ChangeReason.Move => CacheAction.Moved,
            ChangeReason.Refresh => CacheAction.Refreshed,
            _ => CacheAction.Updated
        };
        TrackChanged(item, cacheAction, currentIndex, previousIndex, previous);
        EmitStream(cacheAction, item, currentIndex: currentIndex, previousIndex: previousIndex, previous: previous);
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Clears all tracked item history, removing records of added, changed, and removed items.</summary>
    /// <remarks>Call this method to reset the internal collections that track item changes. After calling
    /// this method, any previous history of item additions, modifications, or removals will be lost.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ClearHistory()
    {
        _itemsAddedCollection!.Clear();
        _itemsChangedCollection!.Clear();
        _itemsRemovedCollection!.Clear();
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(ItemArray);
    }

    /// <summary>Creates a pooled batch and emits it to the stream pipeline with disposal fallback.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="items">The items to copy into the batch.</param>
    /// <param name="currentIndex">The starting index for the batch, or -1 if not applicable.</param>
    private void EmitObservedStreamBatch(CacheAction action, T[] items, int currentIndex = -1)
    {
        var batch = (PooledBatch<T>?)CreateBatch(items);
        try
        {
            EmitStream(action, default, batch, currentIndex);
            batch = null;
        }
        finally
        {
            batch?.Dispose();
        }
    }

    /// <summary>Emits a cache event to the Stream pipeline.</summary>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    /// <param name="batch">An optional batch of items.</param>
    /// <param name="currentIndex">The current index of the item, or -1 if not applicable.</param>
    /// <param name="previousIndex">The previous index of the item, or -1 if not applicable.</param>
    /// <param name="previous">The previous item value (for update operations), or default if not applicable.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitStream(CacheAction action, T? item, PooledBatch<T>? batch = null, int currentIndex = -1, int previousIndex = -1, T? previous = default)
    {
        if (_streamPipeline?.HasObservers != true)
        {
            batch?.Dispose();
            return;
        }

        _streamPipeline.OnNext(new(action, item, batch, currentIndex, previousIndex, previous));
    }

    /// <summary>Provides the RangeObservableCollection implementation.</summary>
    private sealed class RangeObservableCollection : ObservableCollection<T>, IRangeRemovable
    {
        /// <summary>Initializes a new instance of the <see cref="RangeObservableCollection"/> class.</summary>
        public RangeObservableCollection()
        {
        }

        /// <summary>Initializes a new instance of the <see cref="RangeObservableCollection"/> class.</summary>
        /// <param name="items">The items value.</param>
        public RangeObservableCollection(IEnumerable<T> items)
            : base([.. items])
        {
        }

        /// <summary>Adds data for the AddRange operation.</summary>
        /// <param name="items">The items value.</param>
        public void AddRange(T[] items)
        {
            if (items.Length == 0)
            {
                return;
            }

            CheckReentrancy();
            EnsureCapacity(Items.Count + items.Length);
            for (var i = 0; i < items.Length; i++)
            {
                Items.Add(items[i]);
            }

            RaiseReset();
        }

        /// <summary>Inserts data for the InsertRange operation.</summary>
        /// <param name="index">The index value.</param>
        /// <param name="items">The items value.</param>
        public void InsertRange(int index, T[] items)
        {
            if (items.Length == 0)
            {
                return;
            }

            CheckReentrancy();
            EnsureCapacity(Items.Count + items.Length);
            for (var i = 0; i < items.Length; i++)
            {
                Items.Insert(index + i, items[i]);
            }

            RaiseReset();
        }

        /// <summary>Performs the ReplaceAll operation.</summary>
        /// <param name="items">The items value.</param>
        public void ReplaceAll(IReadOnlyList<T> items)
        {
            CheckReentrancy();
            Items.Clear();
            EnsureCapacity(items.Count);
            for (var i = 0; i < items.Count; i++)
            {
                Items.Add(items[i]);
            }

            RaiseReset();
        }

        /// <summary>Performs the ReplaceWithSingle operation.</summary>
        /// <param name="item">The item value.</param>
        public void ReplaceWithSingle(T item)
        {
            CheckReentrancy();
            Items.Clear();
            Items.Add(item);
            RaiseReset();
        }

        /// <summary>Removes data for the RemoveRange operation.</summary>
        /// <param name="index">The index value.</param>
        /// <param name="count">The count value.</param>
        public void RemoveRange(int index, int count)
        {
            if (count == 0)
            {
                return;
            }

            CheckReentrancy();
            for (var i = 0; i < count; i++)
            {
                Items.RemoveAt(index);
            }

            RaiseReset();
        }

        /// <summary>Raises reset notifications.</summary>
        private void RaiseReset()
        {
            OnPropertyChanged(CountPropertyChangedEventArgs);
            OnPropertyChanged(ItemArrayPropertyChangedEventArgs);
            OnCollectionChanged(ResetCollectionChangedEventArgs);
        }

        /// <summary>Ensures state for the EnsureCapacity operation.</summary>
        /// <param name="capacity">The capacity value.</param>
        private void EnsureCapacity(int capacity)
        {
            if (Items is not List<T> list || list.Capacity >= capacity)
            {
                return;
            }

            list.Capacity = capacity;
        }
    }
}
