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
/// <remarks>
/// All public members are thread-safe. Mutations are applied under an internal lock, and notifications (<see cref="CollectionChanged"/>,
/// <see cref="PropertyChanged"/>, <see cref="Stream"/>, <see cref="CurrentItems"/> and the observable collections) are queued in commit
/// order and delivered after the lock is released by one thread at a time. A mutation made from inside a handler is therefore applied
/// immediately but its notifications are delivered after the current handler returns, and a mutation made while another thread is
/// delivering may return before its own notifications have been delivered. Predicates passed to <see cref="RemoveMany"/> and the action
/// passed to <see cref="Edit"/> run under the lock, must not block on other threads, and must not mutate the list.
/// </remarks>
[Serializable]
[DebuggerDisplay("Count = {Count}")]
public sealed partial class ReactiveList<T> : IReactiveList<T>, IReactiveSourceWithOptions, IVersionedSnapshotSource<T>
    where T : notnull
{
    /// <summary>The largest number of requested items matched by scanning instead of hashing.</summary>
    private const int SmallRemovalThreshold = 8;

    /// <summary>The serialized list that stores the collection contents.</summary>
    private readonly List<T> _internalList = [];

    /// <summary>The options for this list instance.</summary>
    [NonSerialized]
    private readonly ReactiveSourceOptions? _options;

    /// <summary>Initializes a new instance of the <see cref="ReactiveList{T}"/> class.</summary>
    public ReactiveList() => InitializeRuntimeState();

    /// <summary>Initializes a new instance of the <see cref="ReactiveList{T}"/> class.</summary>
    /// <param name="items">The items.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is <see langword="null"/>.</exception>
    public ReactiveList(IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        _internalList.AddRange(items);
        InitializeRuntimeState();
    }

    /// <summary>Initializes a new instance of the <see cref="ReactiveList{T}"/> class.</summary>
    /// <param name="item">The item.</param>
    public ReactiveList(T item)
    {
        _internalList.Add(item);
        InitializeRuntimeState();
    }

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <inheritdoc/>
    public int Count => Volatile.Read(ref _count);

    /// <inheritdoc/>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <inheritdoc/>
    public bool IsFixedSize => false;

    /// <inheritdoc/>
    public bool IsReadOnly => false;

    /// <inheritdoc/>
    public bool IsSynchronized => false;

    /// <inheritdoc/>
    public ReactiveSourceOptions Options
    {
        get => _options ?? ReactiveSourceOptions.Default;
        init
        {
            ArgumentExceptionHelper.ThrowIfNull(value);
            _options = value;
        }
    }

    /// <summary>Gets the current version number of the collection, which is incremented on each modification.</summary>
    /// <remarks>This property can be read without taking the list lock.</remarks>
    public long Version => Interlocked.Read(ref _version);

    /// <inheritdoc/>
    public object SyncRoot => this;

    /// <inheritdoc/>
    object? IList.this[int index]
    {
        get => GetItem(index);
        set => SetItem(index, CoerceItem(value));
    }

    /// <inheritdoc/>
    public T this[int index]
    {
        get => GetItem(index);
        set => SetItem(index, value);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item) => _ = AddCore(item);

    /// <inheritdoc/>
    public int Add(object? value)
    {
        var item = CoerceItem(value);
        return AddCore(item);
    }

    /// <summary>Creates a snapshot of current items as an array.</summary>
    /// <returns>An array containing all current items.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] ToArray()
    {
        // An existing snapshot is immutable and already describes the latest committed contents, so copying it needs no lock.
        var snapshot = Volatile.Read(ref _snapshot);
        return snapshot is null ? ToArraySlow() : snapshot.AsSpan().ToArray();
    }

    /// <inheritdoc/>
    public T[] CopyVersioned(out long version)
    {
        lock (SynchronizationLock)
        {
            version = _version;
            return _internalList.ToArray();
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

        AddRangeCore(items.ToArray());
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is <see langword="null"/>.</exception>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        var itemArray = CopyToArray(items);
        if (itemArray.Length == 0)
        {
            return;
        }

        AddRangeCore(itemArray);
    }

    /// <summary>Copies the items to the specified span.</summary>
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

            for (var i = 0; i < _internalList.Count; i++)
            {
                destination[i] = _internalList[i];
            }
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="array"/> is <see langword="null"/>.</exception>
    public void CopyTo(T[] array, int arrayIndex)
    {
        ArgumentExceptionHelper.ThrowIfNull(array);

        lock (SynchronizationLock)
        {
            _internalList.CopyTo(array, arrayIndex);
        }
    }

    /// <inheritdoc/>
    public void CopyTo(Array array, int index)
    {
        ArgumentExceptionHelper.ThrowIfNull(array);
        ValidateNonGenericCopyTarget(array, index);

        if (array is T[] tArray)
        {
            ValidateSpace(array, index, Count);
            CopyTo(tArray, index);
        }
        else if (array is object[] objects)
        {
            CopyToObjects(objects, index);
        }
        else
        {
            throw new ArgumentException("Invalid array type.", nameof(array));
        }
    }

    /// <summary>Gets a read-only span over a snapshot of the items.</summary>
    /// <returns>A span over the items as they were when this method ran.</returns>
    /// <remarks>
    /// The span is a point-in-time view. It never changes and never throws when other threads mutate the list, but it also
    /// never shows those later mutations: call this method again to see them. Calls made with no mutation in between return
    /// the same shared snapshot without copying. The snapshot must be treated as read-only.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<T> AsSpan() => new(Volatile.Read(ref _snapshot) ?? SnapshotSlow());

    /// <summary>Gets a read-only memory region over a snapshot of the items.</summary>
    /// <returns>A read-only memory region over the items as they were when this method ran.</returns>
    /// <remarks>
    /// The region has the same contract as <see cref="AsSpan"/>: it is a point-in-time view that later mutations do not change,
    /// and it is shared with <see cref="AsSpan"/> and enumeration until the next mutation. It stays valid after the list is
    /// disposed. It must be treated as read-only.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlyMemory<T> AsMemory() => Volatile.Read(ref _snapshot) ?? SnapshotSlow();

    /// <summary>Clears all items from the list; the internal array capacity is kept for reuse.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ClearWithoutDeallocation() => Clear();

    /// <summary>Clears all items from the list; the internal array capacity is kept for reuse.</summary>
    /// <param name="notifyChange">Whether to notify observers; when <see langword="false"/> only the <see cref="Items"/> mirror is updated
    /// and <see cref="VersionedStream"/> carries one payloadless <see cref="CacheAction.Reset"/>, so a versioned replica stays equal to the list.</param>
    public void ClearWithoutDeallocation(bool notifyChange)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            if (_internalList.Count == 0 && (!notifyChange || CanSkipHistoryReset()))
            {
                return;
            }

            change = ClearLocked(notifyChange);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void ICollection<T>.Clear() => ((IList)this).Clear();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList.Clear() => ClearWithoutDeallocation();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear() => ClearWithoutDeallocation(notifyChange: true);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        return snapshot is not null ? Array.IndexOf(snapshot, item) >= 0 : IndexOfSlow(item) >= 0;
    }

    /// <inheritdoc/>
    public bool Contains(object? value) => IsCompatibleObject(value) && Contains((T)value!);

    /// <summary>Applies several changes as one notification.</summary>
    /// <param name="editAction">The action to perform on the list; it runs under the list lock and must not mutate the list directly.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="editAction"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown, from the action, when it mutates this list instead of the supplied editor.</exception>
    /// <remarks>
    /// An edit that changes the contents or only the order is announced once: <see cref="CollectionChanged"/> raises one reset, and <see cref="Stream"/>
    /// carries a <c>Cleared</c> notification followed by one <c>BatchAdded</c> notification with the whole new contents, so replaying the stream
    /// from any earlier copy ends equal to the list. <see cref="ItemsAdded"/> and <see cref="ItemsRemoved"/> show the net change. An edit with no
    /// net effect announces nothing. If the action throws, the changes it already made are kept and announced before the exception propagates.
    /// If the equality or hash code of an item throws while the net change is worked out, the edit is still committed and announced, with
    /// empty <see cref="ItemsAdded"/> and <see cref="ItemsRemoved"/>, and the exception propagates.
    /// </remarks>
    public void Edit(Action<IEditableList<T>> editAction)
    {
        ArgumentExceptionHelper.ThrowIfNull(editAction);

        var change = default(ListChange<T>);
        var owner = false;
        Exception? failure = null;
        try
        {
            lock (SynchronizationLock)
            {
                EnterMutation();
                var before = SnapshotLocked();
                _inCallback = true;
                try
                {
                    editAction(new EditableListWrapper<T>(_internalList));
                }
                finally
                {
                    _inCallback = false;
                    owner = PublishEdit(before, out change, out failure);
                }
            }
        }
        finally
        {
            if (owner)
            {
                Drain(in change);
            }
        }

        RethrowIfFailed(failure);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => new SnapshotArrayEnumerator<T>(Volatile.Read(ref _snapshot) ?? SnapshotSlow());

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(T item)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        return snapshot is not null ? Array.IndexOf(snapshot, item) : IndexOfSlow(item);
    }

    /// <inheritdoc/>
    public int IndexOf(object? value) => IsCompatibleObject(value) ? IndexOf((T)value!) : -1;

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, T item)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            _internalList.Insert(index, item);
            change = CreateAdded(item, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, object? value) => Insert(index, CoerceItem(value));

    /// <summary>Inserts a range of items at an index.</summary>
    /// <param name="index">The index at which to insert the first item.</param>
    /// <param name="items">The items.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    public void InsertRange(int index, IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        var itemArray = CopyToArray(items);
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            if (index < 0 || index > _internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            if (itemArray.Length == 0)
            {
                return;
            }

            _internalList.InsertRange(index, itemArray);
            change = CreateAddedRange(itemArray, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <summary>Moves an item from one index to another.</summary>
    /// <param name="oldIndex">The current index of the item.</param>
    /// <param name="newIndex">The new index for the item.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when either index is outside the list.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Move(int oldIndex, int newIndex)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            ValidateMoveIndexes(oldIndex, newIndex);
            if (oldIndex == newIndex)
            {
                return;
            }

            var item = _internalList[oldIndex];
            _internalList.RemoveAt(oldIndex);
            _internalList.Insert(newIndex, item);
            change = CreateMoved(item, newIndex, oldIndex);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(T item)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            var index = _internalList.IndexOf(item);
            if (index < 0)
            {
                return false;
            }

            var removed = _internalList[index];
            _internalList.RemoveAt(index);
            change = CreateRemoved(removed, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }

        return true;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is <see langword="null"/>.</exception>
    /// <remarks>Each requested item removes one matching occurrence, earliest first, in a single pass.</remarks>
    public void Remove(IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        var requested = CopyToArray(items);
        if (requested.Length == 0)
        {
            return;
        }

        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            var removed = RemoveRequestedLocked(requested);
            if (removed.Length == 0)
            {
                return;
            }

            change = CreateRemovedRange(removed, -1);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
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
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="predicate"/> is <see langword="null"/>.</exception>
    /// <remarks>The predicate runs exactly once per item, under the list lock, and the list is unchanged if it throws.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int RemoveMany(Func<T, bool> predicate)
    {
        ArgumentExceptionHelper.ThrowIfNull(predicate);

        ListChange<T> change;
        bool owner;
        int removedCount;
        lock (SynchronizationLock)
        {
            EnterMutation();
            if (_internalList.Count == 0)
            {
                return 0;
            }

            var removed = RemoveMatchingLocked(predicate);
            if (removed.Length == 0)
            {
                return 0;
            }

            removedCount = removed.Length;
            change = CreateRemovedRange(removed, -1) with { IsPredicateRemoval = true };
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }

        return removedCount;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList<T>.RemoveAt(int index) => ((IList)this).RemoveAt(index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IList.RemoveAt(int index) => RemoveAt(index);

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is outside the list.</exception>
    public void RemoveAt(int index)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            if ((uint)index >= (uint)_internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var item = _internalList[index];
            _internalList.RemoveAt(index);
            change = CreateRemoved(item, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> or <paramref name="count"/> is negative, or the range extends past the end of the list.</exception>
    public void RemoveRange(int index, int count)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            ValidateRange(index, count);
            if (count == 0)
            {
                return;
            }

            var removed = new T[count];
            _internalList.CopyTo(index, removed, 0, count);
            _internalList.RemoveRange(index, count);
            change = CreateRemovedRange(removed, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is <see langword="null"/>.</exception>
    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        var itemArray = CopyToArray(items);
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            var old = SnapshotLocked();
            _internalList.Clear();
            _internalList.AddRange(itemArray);
            change = CreateReplaced(itemArray, old);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <inheritdoc/>
    /// <remarks>Nothing happens when <paramref name="item"/> is not in the list.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Update(T item, T newValue)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            var index = _internalList.IndexOf(item);
            if (index < 0)
            {
                return;
            }

            var previous = _internalList[index];
            _internalList[index] = newValue;
            change = CreateUpdated(newValue, previous, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <summary>Releases the stream and observable resources; calling it more than once, or from several threads, is safe.</summary>
    /// <remarks>Reads keep working after disposal, mutations throw <see cref="ObjectDisposedException"/>.</remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var change = new ListChange<T>(ListChangeKind.Complete, 0, default, default, null, null, -1, -1, null);
        bool owner;
        lock (SynchronizationLock)
        {
            // Changes that were committed but not yet delivered are discarded: nothing is announced once disposal has begun.
            DiscardQueued();
            _deferralStart = default;
            owner = BeginDrainOrQueue(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <summary>Determines whether the specified object can be stored in this list.</summary>
    /// <param name="value">The object to test.</param>
    /// <returns>true if the object is of type T, or if both the object and the default value of T are null; otherwise, false.</returns>
    private static bool IsCompatibleObject(object? value) =>
        (value is T) || (value is null && default(T) is null);

    /// <summary>Converts a non-generic value into an item, following the <see cref="IList"/> contract.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is null and <typeparamref name="T"/> cannot hold null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> is not a <typeparamref name="T"/>.</exception>
    private static T CoerceItem(object? value)
    {
        if (value is T item)
        {
            return item;
        }

        if (value is null && default(T) is null)
        {
            return default!;
        }

        throw value is null
            ? new ArgumentNullException(nameof(value))
            : new ArgumentException($"The value is not of type {typeof(T)}.", nameof(value));
    }

    /// <summary>Copies a sequence into a new array that the list owns.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The array.</returns>
    private static T[] CopyToArray(IEnumerable<T> items) => [.. items];

    /// <summary>Validates the destination of a non-generic copy.</summary>
    /// <param name="array">The destination.</param>
    /// <param name="index">The first destination index.</param>
    /// <exception cref="ArgumentException">Thrown when the array is not one-dimensional with a zero lower bound.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is negative.</exception>
    private static void ValidateNonGenericCopyTarget(Array array, int index)
    {
        if (array.Rank != 1)
        {
            throw new ArgumentException("Only single dimensional arrays are supported for the requested action.", nameof(array));
        }

        if (array.GetLowerBound(0) != 0)
        {
            throw new ArgumentException("The lower bound of target array must be zero.", nameof(array));
        }

        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(index);
    }

    /// <summary>Checks that an array has room for items.</summary>
    /// <param name="array">The destination.</param>
    /// <param name="index">The first destination index.</param>
    /// <param name="count">The number of items to copy.</param>
    /// <exception cref="ArgumentException">Thrown when the array is too small.</exception>
    private static void ValidateSpace(Array array, int index, int count)
    {
        if (array.Length - index < count)
        {
            throw new ArgumentException("The number of elements in the source collection is greater than the available space from index to the end of the destination array.", nameof(array));
        }
    }

    /// <summary>Tests whether any item is <see langword="null"/>.</summary>
    /// <param name="items">The items.</param>
    /// <returns><see langword="true"/> when a null is present.</returns>
    private static bool HasNull(T[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            if (items[i] is null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds an item in the first <paramref name="pending"/> entries of an array.</summary>
    /// <param name="requested">The array.</param>
    /// <param name="pending">The number of live entries.</param>
    /// <param name="item">The item to find.</param>
    /// <param name="comparer">The equality comparer.</param>
    /// <returns>The index, or -1.</returns>
    private static int IndexOfPending(T[] requested, int pending, T item, EqualityComparer<T> comparer)
    {
        for (var i = 0; i < pending; i++)
        {
            if (comparer.Equals(requested[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Throws a captured exception with its original stack trace; does nothing for <see langword="null"/>.</summary>
    /// <param name="failure">The captured exception, if any.</param>
    private static void RethrowIfFailed(Exception? failure)
    {
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>Adds items that the list now owns.</summary>
    /// <param name="itemArray">The items.</param>
    private void AddRangeCore(T[] itemArray)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            var start = _internalList.Count;
            _internalList.AddRange(itemArray);
            change = CreateAddedRange(itemArray, start);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <summary>Adds one item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The index of the item.</returns>
    private int AddCore(T item)
    {
        ListChange<T> change;
        bool owner;
        int index;
        lock (SynchronizationLock)
        {
            EnterMutation();
            index = _internalList.Count;
            _internalList.Add(item);
            change = CreateAdded(item, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }

        return index;
    }

    /// <summary>Reads the item at an index, without locking when an immutable snapshot already exists.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The item.</returns>
    private T GetItem(int index)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        return snapshot is not null && (uint)index < (uint)snapshot.Length ? snapshot[index] : GetItemSlow(index);
    }

    /// <summary>Reads the item at an index under the lock, which also reports an out-of-range index.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The item.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private T GetItemSlow(int index)
    {
        lock (SynchronizationLock)
        {
            var item = _internalList[index];

            // Repeated reads with no mutation in between earn a snapshot, so later reads skip the lock; a write-then-read loop never pays the copy.
            CountLockedRead();
            return item;
        }
    }

    /// <summary>Searches the list under the lock, which also earns a snapshot after repeated reads so later searches skip the lock.</summary>
    /// <param name="item">The item to find.</param>
    /// <returns>The index, or -1.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int IndexOfSlow(T item)
    {
        lock (SynchronizationLock)
        {
            var index = _internalList.IndexOf(item);
            CountLockedRead();
            return index;
        }
    }

    /// <summary>Counts a read made under the lock and builds the snapshot once reads keep arriving without a mutation; call with the list lock held.</summary>
    private void CountLockedRead()
    {
        _readsSinceMutation++;
        if (_readsSinceMutation == SnapshotAfterReads)
        {
            _ = SnapshotLocked();
        }
    }

    /// <summary>Copies the contents under the lock.</summary>
    /// <returns>A new array.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private T[] ToArraySlow()
    {
        lock (SynchronizationLock)
        {
            return _internalList.ToArray();
        }
    }

    /// <summary>Gets the shared snapshot under the lock, creating it when a mutation invalidated it.</summary>
    /// <returns>The snapshot.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private T[] SnapshotSlow()
    {
        lock (SynchronizationLock)
        {
            return SnapshotLocked();
        }
    }

    /// <summary>Replaces the item at an index.</summary>
    /// <param name="index">The index.</param>
    /// <param name="value">The new value.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is outside the list.</exception>
    private void SetItem(int index, T value)
    {
        ListChange<T> change;
        bool owner;
        lock (SynchronizationLock)
        {
            EnterMutation();
            if ((uint)index >= (uint)_internalList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var previous = _internalList[index];
            _internalList[index] = value;
            change = CreateUpdated(value, previous, index);
            owner = Publish(in change);
        }

        if (owner)
        {
            Drain(in change);
        }
    }

    /// <summary>Copies the items into an <see cref="object"/> array.</summary>
    /// <param name="array">The destination.</param>
    /// <param name="index">The first destination index.</param>
    /// <exception cref="ArgumentException">Thrown when the array is too small or cannot hold the items.</exception>
    private void CopyToObjects(object[] array, int index)
    {
        try
        {
            lock (SynchronizationLock)
            {
                ValidateSpace(array, index, _internalList.Count);
                for (var i = 0; i < _internalList.Count; i++)
                {
                    array[index + i] = _internalList[i];
                }
            }
        }
        catch (ArrayTypeMismatchException)
        {
            throw new ArgumentException("Invalid array type.", nameof(array));
        }
    }

    /// <summary>Checks both indexes of a move.</summary>
    /// <param name="oldIndex">The source index.</param>
    /// <param name="newIndex">The target index.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when either index is outside the list.</exception>
    private void ValidateMoveIndexes(int oldIndex, int newIndex)
    {
        if ((uint)oldIndex >= (uint)_internalList.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        }

        if ((uint)newIndex >= (uint)_internalList.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        }
    }

    /// <summary>Checks a range against the list.</summary>
    /// <param name="index">The first index.</param>
    /// <param name="count">The number of items.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the range is not inside the list.</exception>
    private void ValidateRange(int index, int count)
    {
        ArgumentOutOfRangeExceptionHelper.ThrowIfNegative(index);

        if (count < 0 || _internalList.Count - index < count)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }
    }

    /// <summary>Clears the list and describes the change.</summary>
    /// <param name="notify">Whether observers are told.</param>
    /// <returns>The change.</returns>
    private ListChange<T> ClearLocked(bool notify)
    {
        if (_internalList.Count == 0)
        {
            return CreateHistoryReset();
        }

        var removed = notify ? SnapshotLocked() : null;
        _internalList.Clear();
        return notify ? CreateCleared(removed!) : CreateClearedSilent();
    }

    /// <summary>Tests whether an empty clear would change the history or raise property notifications.</summary>
    /// <returns>Whether the clear would have no observable effect.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanSkipHistoryReset() =>
        PropertyChanged is null
        && _historyAddedRemoved.Kind is ListChangeKind.None or ListChangeKind.HistoryReset
        && _historyChanged.Kind is ListChangeKind.None or ListChangeKind.HistoryReset;

    /// <summary>Removes the items matching a predicate in one pass.</summary>
    /// <param name="predicate">The predicate.</param>
    /// <returns>The removed items in list order.</returns>
    private T[] RemoveMatchingLocked(Func<T, bool> predicate)
    {
        var count = _internalList.Count;
        var flags = ArrayPool<bool>.Shared.Rent(count);
        try
        {
            var matches = MarkMatches(predicate, flags, count);
            if (matches == 0)
            {
                return [];
            }

            var removed = new T[matches];
            Compact(flags, count, removed);
            return removed;
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(flags);
        }
    }

    /// <summary>Evaluates a predicate once for each item without changing the list.</summary>
    /// <param name="predicate">The predicate.</param>
    /// <param name="flags">Receives one flag per item.</param>
    /// <param name="count">The number of items.</param>
    /// <returns>The number of matches.</returns>
    private int MarkMatches(Func<T, bool> predicate, bool[] flags, int count)
    {
        var matches = 0;
        _inCallback = true;
        try
        {
            for (var i = 0; i < count; i++)
            {
                var match = predicate(_internalList[i]);
                flags[i] = match;
                if (match)
                {
                    matches++;
                }
            }
        }
        finally
        {
            _inCallback = false;
        }

        return matches;
    }

    /// <summary>Moves the kept items to the front and copies the flagged items out.</summary>
    /// <param name="flags">One flag per item; set for the items to remove.</param>
    /// <param name="count">The number of items.</param>
    /// <param name="removed">Receives the removed items.</param>
    private void Compact(bool[] flags, int count, T[] removed)
    {
        var write = 0;
        var removedIndex = 0;
        for (var read = 0; read < count; read++)
        {
            var item = _internalList[read];
            if (flags[read])
            {
                removed[removedIndex] = item;
                removedIndex++;
                continue;
            }

            if (write != read)
            {
                _internalList[write] = item;
            }

            write++;
        }

        _internalList.RemoveRange(write, count - write);
    }

    /// <summary>Removes one occurrence for each requested item, earliest first.</summary>
    /// <param name="requested">The requested items; the array is reordered.</param>
    /// <returns>The removed items in list order.</returns>
    private T[] RemoveRequestedLocked(T[] requested)
    {
        var count = _internalList.Count;
        if (count == 0)
        {
            return [];
        }

        // Item equality and hash codes are user code, so every match is decided before the first item moves: a throw leaves the list untouched.
        var flags = ArrayPool<bool>.Shared.Rent(count);
        try
        {
            _inCallback = true;
            int matches;
            try
            {
                matches = requested.Length <= SmallRemovalThreshold || HasNull(requested)
                    ? MarkByScan(requested, flags, count)
                    : MarkByCounts(requested, flags, count);
            }
            finally
            {
                _inCallback = false;
            }

            if (matches == 0)
            {
                return [];
            }

            var removed = new T[matches];
            Compact(flags, count, removed);
            return removed;
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(flags);
        }
    }

    /// <summary>Flags the list items that match a short pending array, without changing the list.</summary>
    /// <param name="requested">The pending items; matched entries are swapped out.</param>
    /// <param name="flags">Receives one flag per item.</param>
    /// <param name="count">The number of items.</param>
    /// <returns>The number of flagged items.</returns>
    private int MarkByScan(T[] requested, bool[] flags, int count)
    {
        var comparer = EqualityComparer<T>.Default;
        var pending = requested.Length;
        var matches = 0;
        for (var read = 0; read < count; read++)
        {
            var match = pending > 0 ? IndexOfPending(requested, pending, _internalList[read], comparer) : -1;
            flags[read] = match >= 0;
            if (match < 0)
            {
                continue;
            }

            pending--;
            requested[match] = requested[pending];
            matches++;
        }

        return matches;
    }

    /// <summary>Flags the list items that match a table of requested counts, without changing the list.</summary>
    /// <param name="requested">The requested items.</param>
    /// <param name="flags">Receives one flag per item.</param>
    /// <param name="count">The number of items.</param>
    /// <returns>The number of flagged items.</returns>
    private int MarkByCounts(T[] requested, bool[] flags, int count)
    {
        var counts = new Dictionary<T, int>(requested.Length);
        for (var i = 0; i < requested.Length; i++)
        {
            DictionaryCompat.Increment(counts, requested[i]);
        }

        var matches = 0;
        for (var read = 0; read < count; read++)
        {
            // A null supplied by a caller that did not enforce the type constraint is never matched.
            var item = _internalList[read];
            var match = item is not null && DictionaryCompat.TryConsume(counts, item);
            flags[read] = match;
            if (match)
            {
                matches++;
            }
        }

        return matches;
    }

    /// <summary>Computes and publishes the net change of an edit.</summary>
    /// <param name="before">The contents before the edit.</param>
    /// <param name="change">Receives the change.</param>
    /// <param name="failure">Receives the exception thrown by item equality while the difference was worked out, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the caller must deliver <paramref name="change"/>.</returns>
    private bool PublishEdit(T[] before, out ListChange<T> change, out Exception? failure)
    {
        change = default;
        if (!TryComputeDifference(before, out var added, out var removed, out failure))
        {
            return false;
        }

        change = CreateEdited(before, added, removed);
        return Publish(in change);
    }

    /// <summary>Works out which items were added and removed, running item equality under the lock without letting a throw escape.</summary>
    /// <param name="before">The contents before the change.</param>
    /// <param name="added">Receives the added items; empty when the calculation failed.</param>
    /// <param name="removed">Receives the removed items; empty when the calculation failed.</param>
    /// <param name="failure">Receives the exception thrown by item equality, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the contents differ, which is also the answer when the calculation failed, because the change is already applied.</returns>
    /// <remarks>The caller commits and announces the change and then rethrows <paramref name="failure"/>.</remarks>
    private bool TryComputeDifference(T[] before, out T[] added, out T[] removed, out Exception? failure)
    {
        failure = null;
        _inCallback = true;
        try
        {
            return ListMultisetDifference.Compute(before, _internalList, out added, out removed);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = ex;
            added = [];
            removed = [];
            return true;
        }
        finally
        {
            _inCallback = false;
        }
    }
}
