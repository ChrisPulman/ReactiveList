// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An item whose equality or hash code fails once armed, to model user code that throws in the middle of a collection operation.</summary>
internal sealed class ThrowingEqualityItem : IEquatable<ThrowingEqualityItem>
{
    /// <summary>The hash code shared by every item that asks for one, which puts them in the same shard.</summary>
    private readonly int? _sharedHash;

    /// <summary>Initializes a new instance of the <see cref="ThrowingEqualityItem"/> class.</summary>
    /// <param name="name">The identity of the item.</param>
    /// <param name="sharedHash">A hash code to use instead of the name's, or <see langword="null"/>.</param>
    internal ThrowingEqualityItem(string name, int? sharedHash = null)
    {
        Name = name;
        _sharedHash = sharedHash;
        Failure = new(name);
    }

    /// <summary>Gets the identity of the item.</summary>
    internal string Name { get; }

    /// <summary>Gets the switch that makes this item's equality and hash code fail.</summary>
    internal FailureSwitch Failure { get; }

    /// <inheritdoc/>
    public bool Equals(ThrowingEqualityItem? other)
    {
        if (other is null)
        {
            return false;
        }

        Failure.CheckEquals();
        other.Failure.CheckEquals();
        return Name == other.Name;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ThrowingEqualityItem other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        Failure.CheckHash();
        return _sharedHash ?? StringComparer.Ordinal.GetHashCode(Name);
    }

    /// <inheritdoc/>
    public override string ToString() => Name;

    /// <summary>Holds the armed state of one item, away from the members the hash code depends on.</summary>
    internal sealed class FailureSwitch
    {
        /// <summary>The name of the item that owns this switch.</summary>
        private readonly string _owner;

        /// <summary>Initializes a new instance of the <see cref="FailureSwitch"/> class.</summary>
        /// <param name="owner">The name of the item that owns the switch.</param>
        internal FailureSwitch(string owner) => _owner = owner;

        /// <summary>Gets or sets a value indicating whether the hash code fails.</summary>
        internal bool OnHash { get; set; }

        /// <summary>Gets or sets a value indicating whether equality fails when the item takes part.</summary>
        internal bool OnEquals { get; set; }

        /// <summary>Fails when the hash code is armed.</summary>
        /// <exception cref="InvalidOperationException">The hash code was armed to fail.</exception>
        internal void CheckHash()
        {
            if (OnHash)
            {
                throw new InvalidOperationException($"GetHashCode failed for {_owner}.");
            }
        }

        /// <summary>Fails when equality is armed.</summary>
        /// <exception cref="InvalidOperationException">Equality was armed to fail.</exception>
        internal void CheckEquals()
        {
            if (OnEquals)
            {
                throw new InvalidOperationException($"Equals failed for {_owner}.");
            }
        }
    }
}
