// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An item whose hash code takes only a few values, so many distinct items collide.</summary>
internal sealed class CollidingItem : IEquatable<CollidingItem>
{
    /// <summary>Initializes a new instance of the <see cref="CollidingItem"/> class.</summary>
    /// <param name="id">The identity of the item.</param>
    /// <param name="group">The group that also determines the hash code.</param>
    internal CollidingItem(int id, int group)
    {
        Id = id;
        Group = group;
    }

    /// <summary>Gets the identity of the item.</summary>
    internal int Id { get; }

    /// <summary>Gets the group that determines the hash code.</summary>
    internal int Group { get; }

    /// <inheritdoc/>
    public bool Equals(CollidingItem? other) => other is not null && Id == other.Id && Group == other.Group;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CollidingItem other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Group;

    /// <inheritdoc/>
    public override string ToString() => $"{Id}/{Group}";
}
