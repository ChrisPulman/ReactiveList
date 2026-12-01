// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Holds the secondary indexes a sharded collection has registered, by name.</summary>
/// <typeparam name="TValue">The secondary index value type.</typeparam>
/// <param name="Names">The index names, in registration order.</param>
/// <param name="Indexes">The indexes, in the same order as <paramref name="Names"/>.</param>
/// <remarks>A table is never changed after it is published. Registering an index builds a new table, so readers that hold one
/// need no lock and a collection without indexes pays for no table at all.</remarks>
internal sealed record QuaternaryIndexTable<TValue>(string[] Names, ISecondaryIndex<TValue>[] Indexes)
{
    /// <summary>Creates the table that results from registering an index, replacing an index of the same name.</summary>
    /// <param name="current">The table before the registration, or <see langword="null"/> when no index exists.</param>
    /// <param name="name">The index name.</param>
    /// <param name="index">The index to register.</param>
    /// <returns>The new table.</returns>
    internal static QuaternaryIndexTable<TValue> With(QuaternaryIndexTable<TValue>? current, string name, ISecondaryIndex<TValue> index)
    {
        if (current is null)
        {
            return new([name], [index]);
        }

        var position = current.IndexOf(name);
        var length = position >= 0 ? current.Names.Length : current.Names.Length + 1;
        var names = new string[length];
        var indexes = new ISecondaryIndex<TValue>[length];
        current.Names.CopyTo(names, 0);
        current.Indexes.CopyTo(indexes, 0);
        var slot = position >= 0 ? position : length - 1;
        names[slot] = name;
        indexes[slot] = index;
        return new(names, indexes);
    }

    /// <summary>Finds the index registered under a name.</summary>
    /// <param name="name">The index name.</param>
    /// <param name="index">Receives the index when one is registered under the name.</param>
    /// <returns><see langword="true"/> when an index with that name exists.</returns>
    internal bool TryGet(string name, [MaybeNullWhen(false)] out ISecondaryIndex<TValue> index)
    {
        var position = IndexOf(name);
        if (position < 0)
        {
            index = default;
            return false;
        }

        index = Indexes[position];
        return true;
    }

    /// <summary>Gets the position of an index name.</summary>
    /// <param name="name">The index name.</param>
    /// <returns>The position, or -1 when the name is not registered.</returns>
    private int IndexOf(string name)
    {
        var names = Names;
        for (var i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
