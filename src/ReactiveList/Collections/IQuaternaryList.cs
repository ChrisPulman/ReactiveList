// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif
/// <summary>
/// Represents a list of elements that supports secondary named indexes for efficient querying in addition to standard
/// list operations.
/// </summary>
/// <typeparam name="T">The type of elements contained in the list.</typeparam>
/// <remarks>The IQuaternaryList of T interface extends IList of T by allowing the creation of named indexes on
/// element properties. These indexes enable fast retrieval of elements based on indexed keys. Indexes must be
/// explicitly added before they can be used for querying. This interface is suitable for scenarios where frequent
/// lookups by specific keys are required in addition to sequential access.</remarks>
public interface IQuaternaryList<T> : ICollection<T>, IReactiveSource<T>
    where T : notnull
{
    /// <summary>Gets the number of elements contained in the list.</summary>
    new int Count { get; }

    /// <summary>Gets a value indicating whether the list is read-only.</summary>
    new bool IsReadOnly { get; }

    /// <summary>Returns an enumerator that iterates through the list.</summary>
    /// <returns>An enumerator for the list.</returns>
    new IEnumerator<T> GetEnumerator();

    /// <summary>Adds an index to the collection using the specified name and key selector.</summary>
    /// <typeparam name="TIndexKey">The type of the key used for the index. Must be non-nullable.</typeparam>
    /// <param name="indexName">The unique name of the index to add. Cannot be null or empty.</param>
    /// <param name="keySelector">A function that extracts the key from each element in the collection. Cannot be null.</param>
    /// <remarks>If an index with the specified name already exists, this method may throw an exception or
    /// overwrite the existing index, depending on the implementation. Indexes can improve lookup performance for
    /// queries using the specified key.</remarks>
    void AddIndex<TIndexKey>(string indexName, Func<T?, TIndexKey> keySelector)
        where TIndexKey : notnull;

    /// <summary>Adds the elements of the specified collection to the end of the list.</summary>
    /// <param name="collection">The collection whose elements should be added to the end of the list. The collection itself cannot be null, but
    /// it may contain elements that are null if the list type permits null values.</param>
    /// <remarks>The order of the elements in the new list will match the order in the specified collection.
    /// If the collection is modified while the operation is in progress, the behavior is undefined.</remarks>
    void AddRange(IEnumerable<T> collection);

    /// <summary>Retrieves all entities of type T that match the specified key in the given index.</summary>
    /// <typeparam name="TIndexKey">The type of the key used to query the index. Must be non-nullable.</typeparam>
    /// <param name="indexName">The name of the index to query. Specifies which index to use for the lookup.</param>
    /// <param name="key">The key value to search for within the specified index. Must not be null.</param>
    /// <returns>An enumerable collection of entities of type T that match the specified key. The collection is empty if no
    /// matching entities are found.</returns>
    IEnumerable<T> GetItemsBySecondaryIndex<TIndexKey>(string indexName, TIndexKey key)
        where TIndexKey : notnull;

    /// <summary>Removes all elements in the specified collection from the current collection.</summary>
    /// <param name="collection">The collection of elements to remove from the current collection. All matching elements will be removed. Cannot
    /// be null.</param>
    /// <remarks>If an element in the specified collection does not exist in the current collection, it is
    /// ignored. An element that appears n times in the specified collection removes up to n equal copies.</remarks>
    void RemoveRange(IEnumerable<T> collection);

    /// <summary>Removes all elements that match the specified predicate from the collection.</summary>
    /// <param name="predicate">A function that returns true for elements that should be removed.</param>
    /// <returns>The number of elements removed from the collection.</returns>
    /// <remarks>This method provides an efficient way to remove multiple items based on a condition
    /// without having to enumerate the collection separately.</remarks>
    int RemoveMany(Func<T, bool> predicate);

    /// <summary>Performs a batch edit operation on the collection, ensuring only a single change notification is emitted.</summary>
    /// <param name="editAction">An action that receives an editable list interface to perform modifications.</param>
    /// <remarks>Use this method when making multiple modifications to the collection to improve efficiency
    /// by reducing the number of change notifications. All operations within the edit action are applied atomically.</remarks>
    void Edit(Action<ICollection<T>> editAction);

    /// <summary>Replaces all existing items with new items atomically, emitting a single change notification.</summary>
    /// <param name="collection">The new items to replace all existing items with. Cannot be null.</param>
    /// <remarks>This operation clears all existing items and adds the new items in a single atomic operation.
    /// Only one change notification is emitted for the entire operation.</remarks>
    void ReplaceAll(IEnumerable<T> collection);
}
