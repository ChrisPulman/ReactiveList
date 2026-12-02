// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An item with a unique identity, a small grouping tag and a small rank that is often tied. <see cref="Change"/> alters the tag and rank in place.</summary>
/// <param name="Id">The unique identity.</param>
/// <param name="Tag">The grouping tag.</param>
/// <param name="Rank">The rank used for ordering.</param>
internal sealed record LiveQueryRow(int Id, int Tag, int Rank)
{
    /// <summary>The grouping tag.</summary>
    private int _tag = Tag;

    /// <summary>The rank used for ordering.</summary>
    private int _rank = Rank;

    /// <summary>Gets the grouping tag.</summary>
    public int Tag
    {
        get => _tag;
        init => _tag = value;
    }

    /// <summary>Gets the rank used for ordering.</summary>
    public int Rank
    {
        get => _rank;
        init => _rank = value;
    }

    /// <summary>Alters the tag and rank of this instance in place.</summary>
    /// <param name="tag">The new tag.</param>
    /// <param name="rank">The new rank.</param>
    internal void Change(int tag, int rank)
    {
        _tag = tag;
        _rank = rank;
    }
}
