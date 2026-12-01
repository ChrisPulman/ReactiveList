// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <summary>
/// Represents a two-dimensional reactive list, where each element is itself a reactive list of items of type
/// <typeparamref name="T"/>. Provides methods for managing and observing changes to a collection of collections in a
/// reactive manner.
/// </summary>
/// <typeparam name="T">The type of elements contained in the inner lists. Must be non-nullable.</typeparam>
/// <remarks>
/// The outer list is a <see cref="ReactiveList{T}"/> of rows that this type holds and forwards to, so it behaves like that
/// list for every outer operation, including the versioned snapshot and stream that views use to start without missing a change.
/// Disposing it also disposes every row it holds at that moment. Views read <see cref="Options"/> from this list.
/// </remarks>
[DebuggerDisplay("Rows = {Count}")]
public sealed class Reactive2DList<T> : IReactiveList<ReactiveList<T>>, IReactiveSourceWithOptions, IVersionedSnapshotSource<ReactiveList<T>>
    where T : notnull
{
    /// <summary>The outer list of rows.</summary>
    private readonly ReactiveList<ReactiveList<T>> _rows;

    /// <summary>Guards the attachment of the event forwarders.</summary>
    private readonly Lock _gate = new();

    /// <summary>The handlers of <see cref="CollectionChanged"/>; guarded by <see cref="_gate"/> for writes.</summary>
    private NotifyCollectionChangedEventHandler? _collectionChanged;

    /// <summary>The handlers of <see cref="PropertyChanged"/>; guarded by <see cref="_gate"/> for writes.</summary>
    private PropertyChangedEventHandler? _propertyChanged;

    /// <summary>Non-zero once the list has been disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="Reactive2DList{T}"/> class.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Reactive2DList() => _rows = [];

    /// <summary>Initializes a new instance of the <see cref="Reactive2DList{T}"/> class with the specified collection of item sequences.</summary>
    /// <param name="items">A collection of sequences, where each inner sequence represents the items for a row in the two-dimensional list.</param>
    /// <exception cref="ArgumentNullException">Thrown if items is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Reactive2DList(IEnumerable<IEnumerable<T>> items) => _rows = new(CreateRows(items));

    /// <summary>Initializes a new instance of the <see cref="Reactive2DList{T}"/> class with the specified collection of <see cref="ReactiveList{T}"/> items.</summary>
    /// <param name="items">The collection of <see cref="ReactiveList{T}"/> instances to include in the two-dimensional list. Cannot be null.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Reactive2DList(IEnumerable<ReactiveList<T>> items) => _rows = new(items);

    /// <summary>Initializes a new instance of the <see cref="Reactive2DList{T}"/> class with the specified collection of items.</summary>
    /// <param name="items">The collection of items to initialize the list with. Each item will be wrapped in a <see cref="ReactiveList{T}"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown if items is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Reactive2DList(IEnumerable<T> items) => _rows = new(CreateSingleItemRows(items));

    /// <summary>Initializes a new instance of the <see cref="Reactive2DList{T}"/> class containing a single row initialized with the specified reactive list.</summary>
    /// <param name="item">The reactive list to use as the initial row of the two-dimensional list. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="item"/> is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Reactive2DList(ReactiveList<T> item) => _rows = new([item ?? throw new ArgumentNullException(nameof(item))]);

    /// <summary>Initializes a new instance of the <see cref="Reactive2DList{T}"/> class containing a single item.</summary>
    /// <param name="item">The item to include as the initial element in the list.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Reactive2DList(T item) => _rows = new(CreateSingleRow(item));

    /// <inheritdoc/>
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            lock (_gate)
            {
                var first = _collectionChanged is null;
                _collectionChanged += value;
                if (first && _collectionChanged is not null)
                {
                    _rows.CollectionChanged += ForwardCollectionChanged;
                }
            }
        }

        remove
        {
            lock (_gate)
            {
                _collectionChanged -= value;
                if (_collectionChanged is null)
                {
                    _rows.CollectionChanged -= ForwardCollectionChanged;
                }
            }
        }
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            lock (_gate)
            {
                var first = _propertyChanged is null;
                _propertyChanged += value;
                if (first && _propertyChanged is not null)
                {
                    _rows.PropertyChanged += ForwardPropertyChanged;
                }
            }
        }

        remove
        {
            lock (_gate)
            {
                _propertyChanged -= value;
                if (_propertyChanged is null)
                {
                    _rows.PropertyChanged -= ForwardPropertyChanged;
                }
            }
        }
    }

    /// <inheritdoc cref="ReactiveList{T}.Added"/>
    public IObservable<IEnumerable<ReactiveList<T>>> Added => _rows.Added;

    /// <inheritdoc cref="ReactiveList{T}.Changed"/>
    public IObservable<IEnumerable<ReactiveList<T>>> Changed => _rows.Changed;

    /// <inheritdoc/>
    public int Count => _rows.Count;

    /// <inheritdoc cref="ReactiveList{T}.CurrentItems"/>
    public IObservable<IEnumerable<ReactiveList<T>>> CurrentItems => _rows.CurrentItems;

    /// <inheritdoc/>
    public bool IsDisposed => _rows.IsDisposed;

    /// <inheritdoc/>
    public bool IsFixedSize => _rows.IsFixedSize;

    /// <inheritdoc/>
    public bool IsReadOnly => _rows.IsReadOnly;

    /// <inheritdoc/>
    public bool IsSynchronized => _rows.IsSynchronized;

    /// <inheritdoc/>
    public ReactiveSourceOptions Options { get; init; } = ReactiveSourceOptions.Default;

    /// <inheritdoc cref="ReactiveList{T}.Items"/>
    public ReadOnlyObservableCollection<ReactiveList<T>> Items => _rows.Items;

    /// <inheritdoc cref="ReactiveList{T}.ItemsAdded"/>
    public ReadOnlyObservableCollection<ReactiveList<T>> ItemsAdded => _rows.ItemsAdded;

    /// <inheritdoc cref="ReactiveList{T}.ItemsChanged"/>
    public ReadOnlyObservableCollection<ReactiveList<T>> ItemsChanged => _rows.ItemsChanged;

    /// <inheritdoc cref="ReactiveList{T}.ItemsRemoved"/>
    public ReadOnlyObservableCollection<ReactiveList<T>> ItemsRemoved => _rows.ItemsRemoved;

    /// <inheritdoc cref="ReactiveList{T}.Removed"/>
    public IObservable<IEnumerable<ReactiveList<T>>> Removed => _rows.Removed;

    /// <inheritdoc/>
    public IObservable<CacheNotify<ReactiveList<T>>> Stream => _rows.Stream;

    /// <inheritdoc/>
    public object SyncRoot => _rows.SyncRoot;

    /// <inheritdoc/>
    public long Version => _rows.Version;

    /// <inheritdoc/>
    public IObservable<VersionedNotification<ReactiveList<T>>> VersionedStream => _rows.VersionedStream;

    /// <inheritdoc/>
    object? IList.this[int index]
    {
        get => ((IList)_rows)[index];
        set => ((IList)_rows)[index] = value;
    }

    /// <inheritdoc/>
    public ReactiveList<T> this[int index]
    {
        get => _rows[index];
        set => _rows[index] = value;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(ReactiveList<T> item) => _rows.Add(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Add(object? value) => _rows.Add(value);

    /// <inheritdoc cref="ReactiveList{T}.AddRange(IEnumerable{T})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddRange(IEnumerable<ReactiveList<T>> items) => _rows.AddRange(items);

    /// <inheritdoc cref="ReactiveList{T}.AddRange(ReadOnlySpan{T})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddRange(ReadOnlySpan<ReactiveList<T>> items) => _rows.AddRange(items);

    /// <summary>Adds a collection of sequences to the current collection, appending each inner sequence as a separate item.</summary>
    /// <param name="items">A collection of sequences to add. Each inner sequence is added as a single item. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    public void AddRange(IEnumerable<IEnumerable<T>> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        _rows.AddRange(CreateRows(items));
    }

    /// <summary>Adds the elements of the specified collection to the current collection.</summary>
    /// <param name="items">The collection of items to add. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        _rows.AddRange(CreateSingleItemRows(items));
    }

    /// <summary>Adds the specified items to the inner collection at the given outer index.</summary>
    /// <param name="outerIndex">The zero-based index of the outer collection whose inner collection will receive the new items. Must be greater
    /// than or equal to 0 and less than the total number of outer collections.</param>
    /// <param name="items">The sequence of items to add to the inner collection. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="outerIndex"/> is less than 0 or greater than or equal to the number of outer
    /// collections.</exception>
    public void AddToInner(int outerIndex, IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        GetRow(outerIndex).AddRange(items);
    }

    /// <summary>Adds the specified item to the inner collection at the given outer index.</summary>
    /// <param name="outerIndex">The zero-based index of the outer collection whose inner collection will receive the item. Must be greater than
    /// or equal to 0 and less than the total number of outer collections.</param>
    /// <param name="item">The item to add to the inner collection at the specified outer index.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="outerIndex"/> is less than 0 or greater than or equal to the number of outer
    /// collections.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddToInner(int outerIndex, T item) => GetRow(outerIndex).Add(item);

    /// <inheritdoc cref="ReactiveList{T}.AsMemory"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlyMemory<ReactiveList<T>> AsMemory() => _rows.AsMemory();

    /// <inheritdoc cref="ReactiveList{T}.AsSpan"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<ReactiveList<T>> AsSpan() => _rows.AsSpan();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear() => _rows.Clear();

    /// <inheritdoc cref="ReactiveList{T}.ClearWithoutDeallocation()"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ClearWithoutDeallocation() => _rows.ClearWithoutDeallocation();

    /// <inheritdoc cref="ReactiveList{T}.ClearWithoutDeallocation(bool)"/>
    /// <param name="notifyChange">Whether to notify observers.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ClearWithoutDeallocation(bool notifyChange) => _rows.ClearWithoutDeallocation(notifyChange);

    /// <summary>Removes all elements from the inner collection at the specified outer index.</summary>
    /// <param name="outerIndex">The zero-based index of the outer collection whose inner collection will be cleared. Must be greater than or
    /// equal to 0 and less than the value of Count.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when outerIndex is less than 0 or greater than or equal to Count.</exception>
    public void ClearInner(int outerIndex)
    {
        var row = GetRow(outerIndex);
        row.Clear();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(ReactiveList<T> item) => _rows.Contains(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(object? value) => _rows.Contains(value);

    /// <inheritdoc cref="ReactiveList{T}.CopyTo(Span{T})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(Span<ReactiveList<T>> destination) => _rows.CopyTo(destination);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(ReactiveList<T>[] array, int arrayIndex) => _rows.CopyTo(array, arrayIndex);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(Array array, int index) => _rows.CopyTo(array, index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReactiveList<T>[] CopyVersioned(out long version) => _rows.CopyVersioned(out version);

    /// <summary>Defers notifications about changes to the rows, not changes inside each row.</summary>
    /// <returns>The token that releases this deferral.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public NotificationDeferral DeferNotifications() => _rows.DeferNotifications();

    /// <summary>Disposes every row and then the outer list; calling it more than once, or from several threads, is safe.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Rows are disposed before the outer list; disposing a row twice is harmless.
        foreach (var innerList in _rows.ToArray())
        {
            innerList.Dispose();
        }

        _rows.Dispose();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Edit(Action<IEditableList<ReactiveList<T>>> editAction) => _rows.Edit(editAction);

    /// <summary>Returns a flattened sequence containing all items from each inner collection in the order they appear.</summary>
    /// <returns>An <see cref="IEnumerable{T}"/> that enumerates all items from the inner collections. The sequence is empty if
    /// there are no items.</returns>
    public IEnumerable<T> Flatten()
    {
        // The row snapshot is shared and immutable, so reading it needs no copy and no lock.
        var rows = _rows.AsSpan();
        var total = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            total += rows[i].Count;
        }

        var result = new List<T>(total);
        for (var i = 0; i < rows.Length; i++)
        {
            ListCompat.AddRange(result, rows[i].AsSpan());
        }

        return result;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<ReactiveList<T>> GetEnumerator() => _rows.GetEnumerator();

    /// <summary>Retrieves the element at the specified inner index within the list located at the specified outer index.</summary>
    /// <param name="outerIndex">The zero-based index of the outer list from which to retrieve the inner list. Must be greater than or equal to 0
    /// and less than the total number of outer lists.</param>
    /// <param name="innerIndex">The zero-based index of the item within the selected inner list. Must be greater than or equal to 0 and less
    /// than the number of items in the inner list.</param>
    /// <returns>The element of type T located at the specified inner index within the specified outer list.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when either <paramref name="outerIndex"/> is less than 0 or greater than or equal to the number of outer
    /// lists, or when <paramref name="innerIndex"/> is less than 0 or greater than or equal to the number of items in
    /// the inner list.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T GetItem(int outerIndex, int innerIndex)
    {
        var innerList = GetRow(outerIndex);
        try
        {
            return innerList[innerIndex];
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentOutOfRangeException(nameof(innerIndex));
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(ReactiveList<T> item) => _rows.IndexOf(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(object? value) => _rows.IndexOf(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, ReactiveList<T> item) => _rows.Insert(index, item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Insert(int index, object? value) => _rows.Insert(index, value);

    /// <summary>Inserts an item into the collection at the specified index.</summary>
    /// <param name="index">The zero-based index at which the item should be inserted.</param>
    /// <param name="item">The item to insert into the collection. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="item"/> is null.</exception>
    public void Insert(int index, T item)
    {
        ArgumentExceptionHelper.ThrowIfNull(item);

        ReactiveList<T> row = new(item);
        _rows.Insert(index, row);
    }

    /// <summary>Inserts the specified collection of items into the inner list at the given position within the outer list.</summary>
    /// <param name="outerIndex">The zero-based index in the outer list of the row to insert into.</param>
    /// <param name="items">The collection of items to insert. Cannot be null.</param>
    /// <param name="innerIndex">The zero-based index in the inner list at which to begin inserting the items.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    public void Insert(int outerIndex, IEnumerable<T> items, int innerIndex)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        GetRow(outerIndex).InsertRange(innerIndex, items);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InsertRange(int index, IEnumerable<ReactiveList<T>> items) => _rows.InsertRange(index, items);

    /// <summary>Inserts the elements of a collection into the list at the specified index as a new row.</summary>
    /// <param name="index">The zero-based index at which the new row should be inserted.</param>
    /// <param name="items">The collection of elements to insert as a row. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    public void InsertRange(int index, IEnumerable<T> items)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        ReactiveList<T> row = new(items);
        _rows.Insert(index, row);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Move(int oldIndex, int newIndex) => _rows.Move(oldIndex, newIndex);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Remove(ReactiveList<T> item) => _rows.Remove(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Remove(IEnumerable<ReactiveList<T>> items) => _rows.Remove(items);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Remove(object? value) => _rows.Remove(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RemoveAt(int index) => _rows.RemoveAt(index);

    /// <summary>Removes the element at the specified index from the inner collection at the given outer index.</summary>
    /// <param name="outerIndex">The zero-based index of the outer collection containing the inner collection from which to remove the element.
    /// Must be greater than or equal to 0 and less than the total number of outer collections.</param>
    /// <param name="innerIndex">The zero-based index of the element to remove from the specified inner collection.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="outerIndex"/> is less than 0 or greater than or equal to the number of outer
    /// collections.</exception>
    public void RemoveFromInner(int outerIndex, int innerIndex)
    {
        var row = GetRow(outerIndex);
        row.RemoveAt(innerIndex);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int RemoveMany(Func<ReactiveList<T>, bool> predicate) => _rows.RemoveMany(predicate);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RemoveRange(int index, int count) => _rows.RemoveRange(index, count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReplaceAll(IEnumerable<ReactiveList<T>> items) => _rows.ReplaceAll(items);

    /// <summary>Sets the element at the specified inner index within the inner list at the given outer index.</summary>
    /// <param name="outerIndex">The zero-based index of the outer list that contains the inner list to modify. Must be greater than or equal to
    /// 0 and less than the total number of outer lists.</param>
    /// <param name="innerIndex">The zero-based index of the element within the inner list to set. Must be greater than or equal to 0 and less
    /// than the number of elements in the specified inner list.</param>
    /// <param name="value">The new value to assign to the element at the specified inner index.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="outerIndex"/> is less than 0 or greater than or equal to the number of outer lists, or
    /// if <paramref name="innerIndex"/> is less than 0 or greater than or equal to the number of elements in the
    /// specified inner list.</exception>
    public void SetItem(int outerIndex, int innerIndex, T value)
    {
        var innerList = GetRow(outerIndex);
        try
        {
            innerList[innerIndex] = value;
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentOutOfRangeException(nameof(innerIndex));
        }
    }

    /// <inheritdoc cref="ReactiveList{T}.Subscribe"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IDisposable Subscribe(IObserver<IEnumerable<ReactiveList<T>>> observer) => _rows.Subscribe(observer);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReactiveList<T>[] ToArray() => _rows.ToArray();

    /// <summary>Calculates the total number of items contained in all inner lists.</summary>
    /// <returns>The sum of the counts of all inner lists. Returns 0 if there are no items.</returns>
    public int TotalCount()
    {
        var rows = _rows.AsSpan();
        var count = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            count += rows[i].Count;
        }

        return count;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Update(ReactiveList<T> item, ReactiveList<T> newValue) => _rows.Update(item, newValue);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Creates a single-row array containing the specified item.</summary>
    /// <param name="item">The item to include in the initial row.</param>
    /// <returns>An array containing the created row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReactiveList<T>[] CreateSingleRow(T item) => [new(item)];

    /// <summary>Materializes nested item sequences directly into reactive rows.</summary>
    /// <param name="items">The nested item sequences.</param>
    /// <returns>The materialized reactive rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReactiveList<T>[] CreateRows(IEnumerable<IEnumerable<T>> items) =>
        MaterializeRows(items, static rowItems => new(rowItems));

    /// <summary>Materializes individual items directly into single-item reactive rows.</summary>
    /// <param name="items">The items to wrap.</param>
    /// <returns>The materialized single-item rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReactiveList<T>[] CreateSingleItemRows(IEnumerable<T> items) =>
        MaterializeRows(items, static item => new(item));

    /// <summary>Materializes source elements into reactive rows and disposes created rows if iteration fails.</summary>
    /// <typeparam name="TSource">The source element type.</typeparam>
    /// <param name="items">The source elements.</param>
    /// <param name="rowFactory">Creates a row from each source element.</param>
    /// <returns>The materialized reactive rows.</returns>
    private static ReactiveList<T>[] MaterializeRows<TSource>(
        IEnumerable<TSource> items,
        Func<TSource, ReactiveList<T>> rowFactory)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);

        var result = items is ICollection<TSource> collection
            ? new List<ReactiveList<T>>(collection.Count)
            : [];
        var completed = false;
        try
        {
            foreach (var item in items)
            {
                result.Add(rowFactory(item));
            }

            completed = true;
            return result.ToArray();
        }
        finally
        {
            if (!completed)
            {
                DisposeCreatedRows(result);
            }
        }
    }

    /// <summary>Disposes the rows created before an initialization failure.</summary>
    /// <param name="rows">The rows created so far.</param>
    private static void DisposeCreatedRows(List<ReactiveList<T>> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].Dispose();
        }
    }

    /// <summary>Gets the row at an index, reporting the outer index when it is out of range.</summary>
    /// <param name="outerIndex">The row index.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="outerIndex"/> is outside the list.</exception>
    private ReactiveList<T> GetRow(int outerIndex)
    {
        try
        {
            return _rows[outerIndex];
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentOutOfRangeException(nameof(outerIndex));
        }
    }

    /// <summary>Raises <see cref="CollectionChanged"/> with this list as the sender.</summary>
    /// <param name="sender">The outer list that raised the event.</param>
    /// <param name="args">The event arguments.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ForwardCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) => Volatile.Read(ref _collectionChanged)?.Invoke(this, args);

    /// <summary>Raises <see cref="PropertyChanged"/> with this list as the sender.</summary>
    /// <param name="sender">The outer list that raised the event.</param>
    /// <param name="args">The event arguments.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ForwardPropertyChanged(object? sender, PropertyChangedEventArgs args) => Volatile.Read(ref _propertyChanged)?.Invoke(this, args);
}
