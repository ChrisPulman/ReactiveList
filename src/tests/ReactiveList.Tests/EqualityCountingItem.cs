// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A reference item that counts how often it is compared by value, so tests can detect linear searches.</summary>
/// <param name="id">The identity of the item.</param>
internal sealed class EqualityCountingItem(int id) : IEquatable<EqualityCountingItem>
{
    /// <summary>The number of value comparisons made since the last reset.</summary>
    private static int _comparisons;

    /// <summary>Gets the number of value comparisons made since the last reset.</summary>
    internal static int Comparisons => Volatile.Read(ref _comparisons);

    /// <summary>Gets the identity of the item.</summary>
    internal int Id { get; } = id;

    /// <inheritdoc/>
    public bool Equals(EqualityCountingItem? other)
    {
        _ = Interlocked.Increment(ref _comparisons);
        return other is not null && other.Id == Id;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals(object? obj) => Equals(obj as EqualityCountingItem);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => Id;

    /// <summary>Starts counting value comparisons from zero.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ResetComparisons() => Volatile.Write(ref _comparisons, 0);
}
