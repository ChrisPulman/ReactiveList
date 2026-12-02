// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a sorted view re-sorts an item that is written back after its ordering value changed.</summary>
public sealed class SortedViewReplaceTests
{
    /// <summary>The value an item is changed to.</summary>
    private const int Changed = 99;

    /// <summary>The value inserted after the change.</summary>
    private const int Later = 50;

    /// <summary>The initial values.</summary>
    private static readonly int[] Initial = [1, 2, 3, 4, 5];

    /// <summary>The values expected after the first item moved to the end and a later value was added.</summary>
    private static readonly int[] AfterSetIndex = [2, 3, 4, 5, Later, Changed];

    /// <summary>The values expected after the second item moved to the end.</summary>
    private static readonly int[] AfterUpdate = [1, 3, 4, 5, Changed];

    /// <summary>Writing the same mutated instance back moves it to its new sorted position.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetIndex_SameInstanceWithChangedValue_Resorts()
    {
        using var list = new ReactiveList<MutableValue>();
        var items = Initial.Select(static value => new MutableValue(value)).ToArray();
        list.AddRange(items);
        using var view = new SortedReactiveView<MutableValue>(list, MutableValue.ByValue(), Sequencer.Immediate, TimeSpan.Zero);

        items[0].Value = Changed;
        list[0] = items[0];
        list.Add(new(Later));

        await Assert.That(MutableValue.Values(view)).IsEquivalentTo(AfterSetIndex, CollectionOrdering.Matching);
    }

    /// <summary>Updating an item with itself moves it to its new sorted position.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_SameInstanceWithChangedValue_Resorts()
    {
        using var list = new ReactiveList<MutableValue>();
        var items = Initial.Select(static value => new MutableValue(value)).ToArray();
        list.AddRange(items);
        using var view = new SortedReactiveView<MutableValue>(list, MutableValue.ByValue(), Sequencer.Immediate, TimeSpan.Zero);

        items[1].Value = Changed;
        list.Update(items[1], items[1]);

        await Assert.That(MutableValue.Values(view)).IsEquivalentTo(AfterUpdate, CollectionOrdering.Matching);
    }
}
