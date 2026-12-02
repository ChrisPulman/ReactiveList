// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks which items <see cref="ListMultisetDifference"/> reports as added and removed.</summary>
public class ListMultisetDifferenceTests
{
    /// <summary>Equal contents report no difference.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_EqualContents_ReportsNoDifference()
    {
        var differs = ListMultisetDifference.Compute(["a", "b"], ["a", "b"], out var added, out var removed);

        await Assert.That(differs).IsFalse();
        await Assert.That(added).IsEmpty();
        await Assert.That(removed).IsEmpty();
    }

    /// <summary>Items only on one side are reported without a table when the other window is empty.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_OnlyAdditionsOrOnlyRemovals_ReportsThem()
    {
        var grew = ListMultisetDifference.Compute(["a"], ["a", "b"], out var added, out var removedWhenGrown);
        var shrank = ListMultisetDifference.Compute(["a", "b"], ["a"], out var addedWhenShrunk, out var removed);

        using (Assert.Multiple())
        {
            await Assert.That(grew).IsTrue();
            await Assert.That(added).IsEquivalentTo(["b"], CollectionOrdering.Matching);
            await Assert.That(removedWhenGrown).IsEmpty();
            await Assert.That(shrank).IsTrue();
            await Assert.That(removed).IsEquivalentTo(["b"], CollectionOrdering.Matching);
            await Assert.That(addedWhenShrunk).IsEmpty();
        }
    }

    /// <summary>A reordered or replaced middle counts duplicates and nulls.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_ReplacedMiddle_CountsDuplicatesAndNulls()
    {
        string[] before = ["a", null!, "b", "c"];
        List<string> after = ["b", null!, null!, "c"];

        var differs = ListMultisetDifference.Compute(before, after, out var added, out var removed);

        await Assert.That(differs).IsTrue();
        await Assert.That(added.Length).IsEqualTo(1);
        await Assert.That(added[0]).IsNull();
        await Assert.That(removed).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }
}
