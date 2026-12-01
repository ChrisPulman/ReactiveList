// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Finds and registers the secondary indexes of a sharded collection, which keeps them in one array of named entries.</summary>
/// <remarks>An array is never changed after it is published. Registering an index builds a new array, so readers that hold one
/// need no lock and a collection without indexes pays for no array at all.</remarks>
internal static class QuaternaryIndexTable
{
    /// <summary>Creates the array that results from registering an index, replacing an index of the same name.</summary>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="current">The array before the registration, or <see langword="null"/> when no index exists.</param>
    /// <param name="name">The index name.</param>
    /// <param name="index">The index to register.</param>
    /// <returns>The new array.</returns>
    internal static IndexEntry<TValue>[] With<TValue>(IndexEntry<TValue>[]? current, string name, ISecondaryIndex<TValue> index)
    {
        if (current is null)
        {
            return [new(name, index)];
        }

        var position = IndexOf(current, name);
        var entries = new IndexEntry<TValue>[position >= 0 ? current.Length : current.Length + 1];
        current.CopyTo(entries, 0);
        entries[position >= 0 ? position : current.Length] = new(name, index);
        return entries;
    }

    /// <summary>Finds the index registered under a name.</summary>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="entries">The registered indexes.</param>
    /// <param name="name">The index name.</param>
    /// <param name="index">Receives the index when one is registered under the name.</param>
    /// <returns><see langword="true"/> when an index with that name exists.</returns>
    internal static bool TryGet<TValue>(IndexEntry<TValue>[] entries, string name, [MaybeNullWhen(false)] out ISecondaryIndex<TValue> index)
    {
        var position = IndexOf(entries, name);
        if (position < 0)
        {
            index = default;
            return false;
        }

        index = entries[position].Index;
        return true;
    }

    /// <summary>Gets the position of an index name.</summary>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="entries">The registered indexes.</param>
    /// <param name="name">The index name.</param>
    /// <returns>The position, or -1 when the name is not registered.</returns>
    private static int IndexOf<TValue>(IndexEntry<TValue>[] entries, string name)
    {
        for (var i = 0; i < entries.Length; i++)
        {
            if (string.Equals(entries[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
