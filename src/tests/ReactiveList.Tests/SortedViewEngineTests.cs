// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies how <see cref="SortedViewEngine{T}"/> keeps its order when items are refreshed in place.</summary>
public sealed class SortedViewEngineTests
{
    /// <summary>The smallest value the source starts with.</summary>
    private const int Low = 1;

    /// <summary>A value between the first two items.</summary>
    private const int BetweenValue = 2;

    /// <summary>The middle value the source starts with.</summary>
    private const int Middle = 3;

    /// <summary>The largest value the source starts with.</summary>
    private const int High = 5;

    /// <summary>A value that sorts after every other item.</summary>
    private const int LastValue = 10;

    /// <summary>The values the source starts with.</summary>
    private static readonly int[] _initialValues = [Low, Middle, High];

    /// <summary>Verifies a refreshed item that the view does not hold is inserted in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_ItemNotInView_InsertsInOrder()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemRefreshed(0, new(BetweenValue));

            await Assert.That(MutableValue.Values(engine.Sorted)).IsEquivalentTo([Low, BetweenValue, Middle, High], CollectionOrdering.Matching);
        }
    }

    /// <summary>Verifies a refreshed item that still fits its place stays where it is.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_OrderStillHolds_KeepsThePosition()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemRefreshed(1, list[1]);
            engine.ItemRefreshed(0, list[0]);
            engine.ItemRefreshed(list.Count - 1, list[^1]);

            await Assert.That(MutableValue.Values(engine.Sorted)).IsEquivalentTo(_initialValues, CollectionOrdering.Matching);
        }
    }

    /// <summary>Verifies a refreshed item whose value now breaks the order moves to its new place.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_OrderBroken_MovesTheItem()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            list[0].Value = LastValue;

            engine.ItemRefreshed(0, list[0]);

            await Assert.That(MutableValue.Values(engine.Sorted)).IsEquivalentTo([Middle, High, LastValue], CollectionOrdering.Matching);
        }
    }

    /// <summary>Verifies a removal of an item the view does not hold changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRemoved_ItemNotInView_ChangesNothing()
    {
        var (list, engine) = Create();
        using (list)
        using (engine)
        {
            engine.ItemRemoved(0, new(BetweenValue));

            await Assert.That(MutableValue.Values(engine.Sorted)).IsEquivalentTo(_initialValues, CollectionOrdering.Matching);
        }
    }

    /// <summary>Creates a list of the initial values and an engine that sorts it by value.</summary>
    /// <returns>The list and the engine.</returns>
    private static (ReactiveList<MutableValue> List, SortedViewEngine<MutableValue> Engine) Create()
    {
        ReactiveList<MutableValue> list = [];
        foreach (var value in _initialValues)
        {
            list.Add(new(value));
        }

        return (list, new(list, MutableValue.ByValue()));
    }
}
