// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A reference item whose value can change after it was added to a list.</summary>
/// <param name="value">The initial value.</param>
internal sealed class MutableValue(int value) : IComparable<MutableValue>
{
    /// <summary>Gets or sets the value used for ordering and filtering.</summary>
    internal int Value { get; set; } = value;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(MutableValue? other) => other is null ? 1 : Value.CompareTo(other.Value);

    /// <summary>Gets a comparer that orders items by value.</summary>
    /// <returns>The comparer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IComparer<MutableValue> ByValue() => Comparer<MutableValue>.Create(static (left, right) => left.CompareTo(right));

    /// <summary>Reads the values of a sequence.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The values in order.</returns>
    internal static int[] Values(IEnumerable<MutableValue> items) => [.. items.Select(static item => item.Value)];
}
