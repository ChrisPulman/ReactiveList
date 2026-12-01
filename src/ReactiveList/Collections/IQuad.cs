// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif
/// <summary>Defines a contract for a high-performance shard container used within quaternary collections.</summary>
/// <typeparam name="T">The type of each element in the shard.</typeparam>
/// <remarks>
/// IQuad represents an internal shard that stores elements. It is optimized for fast add/remove
/// operations and is not intended to emit its own change notifications. Change tracking is handled
/// by the parent QuaternaryBase collection through its Stream pipeline.
/// </remarks>
public interface IQuad<T> : IEnumerable<T>, IDisposable
{
    /// <summary>Gets the number of elements contained in the shard.</summary>
    int Count { get; }

    /// <summary>Returns an enumerator that iterates through the shard.</summary>
    /// <returns>An enumerator for the shard.</returns>
    new IEnumerator<T> GetEnumerator();

    /// <summary>Removes all items from the shard.</summary>
    /// <remarks>After calling this method, the shard will be empty. This method does not modify the
    /// capacity of the shard, if applicable.</remarks>
    void Clear();
}
