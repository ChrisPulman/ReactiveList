// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a filtered view stays exact when a range is inserted into or removed from the middle of its source.</summary>
public sealed class FilteredViewRangeTests
{
    /// <summary>The number of items the source starts with.</summary>
    private const int Initial = 1_000;

    /// <summary>The index the range is inserted at and removed from.</summary>
    private const int Middle = 500;

    /// <summary>The number of items in the inserted and removed ranges.</summary>
    private const int RangeSize = 300;

    /// <summary>The distance between the values removed one at a time.</summary>
    private const int Stride = 3;

    /// <summary>The number of values removed one at a time.</summary>
    private const int ByValueCount = 50;

    /// <summary>The values are included when they are divisible by this number.</summary>
    private const int Divisor = 3;

    /// <summary>A range inserted in the middle lands in source order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InsertRange_InTheMiddle_KeepsSourceOrder()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(Enumerable.Range(0, Initial).ToArray());
        using var view = new FilteredReactiveView<int>(list, Included, Sequencer.Immediate, TimeSpan.Zero);

        list.InsertRange(Middle, Enumerable.Range(Initial, RangeSize).ToArray());

        await Assert.That(view.Items).IsEquivalentTo(list.ToArray().Where(Included), CollectionOrdering.Matching);
    }

    /// <summary>A range removed from the middle by position leaves the other items in source order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveRange_FromTheMiddle_KeepsSourceOrder()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(Enumerable.Range(0, Initial).ToArray());
        using var view = new FilteredReactiveView<int>(list, Included, Sequencer.Immediate, TimeSpan.Zero);

        list.RemoveRange(Middle, RangeSize);

        await Assert.That(view.Items).IsEquivalentTo(list.ToArray().Where(Included), CollectionOrdering.Matching);
    }

    /// <summary>Items removed by value, in an order unrelated to their positions, leave the other items in source order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveByValue_ScatteredItems_KeepsSourceOrder()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(Enumerable.Range(0, Initial).ToArray());
        using var view = new FilteredReactiveView<int>(list, Included, Sequencer.Immediate, TimeSpan.Zero);

        var removed = new int[ByValueCount];
        for (var i = 0; i < removed.Length; i++)
        {
            removed[i] = (ByValueCount - i) * Stride * Stride;
        }

        list.Remove(removed.AsEnumerable());

        await Assert.That(view.Items).IsEquivalentTo(list.ToArray().Where(Included), CollectionOrdering.Matching);
    }

    /// <summary>Tells whether a value belongs in the view.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value is divisible by the divisor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Included(int value) => value % Divisor == 0;
}
