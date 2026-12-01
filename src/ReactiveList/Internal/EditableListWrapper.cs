// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif
/// <summary>
/// Provides a wrapper around a generic list that supports editable operations and optional synchronization with an
/// observable collection.
/// </summary>
/// <typeparam name="T">The type of elements in the list.</typeparam>
/// <param name="list">The underlying list to wrap.</param>
/// <param name="observableCollection">The observable collection to keep in sync (optional).</param>
/// <remarks>This class enables editing operations such as adding, removing, and moving items in the underlying
/// list. If an observable collection is provided, all changes made through this wrapper are also applied to the
/// observable collection, keeping both collections in sync. This is useful when you need to maintain consistency
/// between a standard list and an observable collection, such as for data binding scenarios.</remarks>
/// <remarks>
/// Initializes a new instance of the <see cref="EditableListWrapper{T}"/> class.
/// </remarks>
internal sealed class EditableListWrapper<T>(List<T> list, ObservableCollection<T>? observableCollection = null) : IEditableList<T>
{
    /// <inheritdoc/>
    public int Count => list.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => false;

    /// <inheritdoc/>
    public T this[int index]
    {
        get => list[index];
        set
        {
            list[index] = value;
            if (observableCollection is null)
            {
                return;
            }

            observableCollection[index] = value;
        }
    }

    /// <inheritdoc/>
    public void Add(T item)
    {
        list.Add(item);
        observableCollection?.Add(item);
    }

    /// <inheritdoc/>
    public void AddRange(IEnumerable<T> items)
    {
        var itemArray = (items as T[]) ?? [.. items];
        list.AddRange(itemArray);
        if (observableCollection is null)
        {
            return;
        }

        foreach (var item in itemArray)
        {
            observableCollection.Add(item);
        }
    }

    /// <inheritdoc/>
    public void Clear()
    {
        list.Clear();
        observableCollection?.Clear();
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item) => list.Contains(item);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(T[] array, int arrayIndex) => list.CopyTo(array, arrayIndex);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => list.GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(T item) => list.IndexOf(item);

    /// <inheritdoc/>
    public void Insert(int index, T item)
    {
        list.Insert(index, item);
        observableCollection?.Insert(index, item);
    }

    /// <inheritdoc/>
    public void Move(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= list.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        }

        if (newIndex < 0 || newIndex >= list.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        }

        if (oldIndex == newIndex)
        {
            return;
        }

        var item = list[oldIndex];
        list.RemoveAt(oldIndex);
        list.Insert(newIndex, item);
        observableCollection?.Move(oldIndex, newIndex);
    }

    /// <inheritdoc/>
    public bool Remove(T item)
    {
        var index = list.IndexOf(item);
        if (index < 0)
        {
            return false;
        }

        list.RemoveAt(index);
        observableCollection?.RemoveAt(index);
        return true;
    }

    /// <inheritdoc/>
    public void RemoveAt(int index)
    {
        list.RemoveAt(index);
        observableCollection?.RemoveAt(index);
    }
}
