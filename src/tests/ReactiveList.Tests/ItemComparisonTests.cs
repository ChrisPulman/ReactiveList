// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="ItemComparison"/> locates items by identity for references and by value for structs.</summary>
public class ItemComparisonTests
{
    /// <summary>A value present in the value-type lists.</summary>
    private const int Present = 10;

    /// <summary>A value present in the value-type lists after <see cref="Present"/>.</summary>
    private const int Later = 20;

    /// <summary>A value absent from the value-type lists.</summary>
    private const int Absent = 30;

    /// <summary>The index of the last <see cref="Present"/> in the three-item lists.</summary>
    private const int LastPresentIndex = 2;

    /// <summary>The enumerable search finds a reference by identity before an equal value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindIndex_Enumerable_PrefersIdentityOverEquality()
    {
        var equalOnly = Name("a");
        var target = Name("a");
        IEnumerable<Named> items = [equalOnly, target];

        await Assert.That(ItemComparison.FindIndex(items, target)).IsEqualTo(1);
    }

    /// <summary>The enumerable search falls back to the first equal reference and reports a miss as -1.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindIndex_Enumerable_FallsBackToEqualReferenceThenMisses()
    {
        var equalOnly = Name("a");
        IEnumerable<Named> items = [Name("b"), equalOnly, Name("a")];

        using (Assert.Multiple())
        {
            await Assert.That(ItemComparison.FindIndex(items, Name("a"))).IsEqualTo(1);
            await Assert.That(ItemComparison.FindIndex(items, Name("z"))).IsEqualTo(-1);
        }
    }

    /// <summary>The enumerable search compares value types by value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindIndex_Enumerable_ComparesValueTypesByValue()
    {
        IEnumerable<int> items = [Later, Present];

        using (Assert.Multiple())
        {
            await Assert.That(ItemComparison.FindIndex(items, Present)).IsEqualTo(1);
            await Assert.That(ItemComparison.FindIndex(items, Absent)).IsEqualTo(-1);
        }
    }

    /// <summary>The list search finds a reference by identity, then by equality, and reports a miss as -1.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindIndex_List_ReferenceTypes_PreferIdentityThenEquality()
    {
        var equalOnly = Name("a");
        var target = Name("a");
        IList<Named> items = [equalOnly, target];
        IList<Named> equalItems = [Name("b"), equalOnly];

        using (Assert.Multiple())
        {
            await Assert.That(ItemComparison.FindIndex(items, target)).IsEqualTo(1);
            await Assert.That(ItemComparison.FindIndex(equalItems, Name("a"))).IsEqualTo(1);
            await Assert.That(ItemComparison.FindIndex(items, Name("z"))).IsEqualTo(-1);
        }
    }

    /// <summary>The list search uses the list's own index lookup for value types.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindIndex_List_ValueTypes_UseIndexOf()
    {
        IList<int> items = [Later, Present];

        await Assert.That(ItemComparison.FindIndex(items, Present)).IsEqualTo(1);
    }

    /// <summary>The last-index search handles reference types, equatable structs in a list and in an array, and structs without equality support.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindLastIndex_CoversReferenceEquatableAndBoxedItems()
    {
        var equalOnly = Name("a");
        var target = Name("a");
        IList<Named> references = [target, equalOnly];
        IList<Named> equalReferences = [equalOnly, Name("b")];
        List<int> equatableList = [Present, Later, Present];
        IList<int> equatableArray = [Present, Later, Present];
        IList<int> equatableMiss = [Present, Later];
        IList<KeyValuePair<int, int>> boxed = [Pair(Present), Pair(Later), Pair(Present)];

        using (Assert.Multiple())
        {
            await Assert.That(ItemComparison.FindLastIndex(references, target)).IsEqualTo(0);
            await Assert.That(ItemComparison.FindLastIndex(equalReferences, Name("a"))).IsEqualTo(0);
            await Assert.That(ItemComparison.FindLastIndex(references, Name("z"))).IsEqualTo(-1);
            await Assert.That(ItemComparison.FindLastIndex(equatableList, Present)).IsEqualTo(LastPresentIndex);
            await Assert.That(ItemComparison.FindLastIndex(equatableArray, Present)).IsEqualTo(LastPresentIndex);
            await Assert.That(ItemComparison.FindLastIndex(equatableMiss, Absent)).IsEqualTo(-1);
            await Assert.That(ItemComparison.FindLastIndex(boxed, Pair(Present))).IsEqualTo(LastPresentIndex);
            await Assert.That(ItemComparison.FindLastIndex(boxed, Pair(Absent))).IsEqualTo(-1);
        }
    }

    /// <summary>The last-index search with a comparer stops at the last match and reports a miss as -1.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindLastIndex_WithComparer_UsesTheComparer()
    {
        IList<int> items = [Present, Later, Present];
        var comparer = EqualityComparer<int>.Default;

        using (Assert.Multiple())
        {
            await Assert.That(ItemComparison.FindLastIndex(items, Present, comparer)).IsEqualTo(LastPresentIndex);
            await Assert.That(ItemComparison.FindLastIndex(items, Absent, comparer)).IsEqualTo(-1);
        }
    }

    /// <summary>Two items are the same occurrence by identity for references and by value for structs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SameItem_ComparesReferencesByIdentityAndStructsByValue()
    {
        var first = Name("a");

        using (Assert.Multiple())
        {
            await Assert.That(ItemComparison.SameItem(first, first)).IsTrue();
            await Assert.That(ItemComparison.SameItem(first, Name("a"))).IsFalse();
            await Assert.That(ItemComparison.SameItem(Present, Present)).IsTrue();
            await Assert.That(ItemComparison.SameItem(Present, Later)).IsFalse();
        }
    }

    /// <summary>Creates a reference item with value equality.</summary>
    /// <param name="name">The name.</param>
    /// <returns>A new item.</returns>
    private static Named Name(string name) => new(name);

    /// <summary>Creates a struct that does not implement <see cref="IEquatable{T}"/>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The struct.</returns>
    private static KeyValuePair<int, int> Pair(int value) => new(value, value);

    /// <summary>A reference type with value equality.</summary>
    /// <param name="Name">The name.</param>
    private sealed record Named(string Name);
}
