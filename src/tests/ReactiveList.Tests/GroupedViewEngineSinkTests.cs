// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="GroupedViewEngine{T, TKey}"/> keeps its groups when the mirror reports changes for items it may not hold.</summary>
public class GroupedViewEngineSinkTests
{
    /// <summary>The first group key.</summary>
    private const string Red = "red";

    /// <summary>The second group key.</summary>
    private const string Blue = "blue";

    /// <summary>A refresh of an item the engine never saw adds it to its group.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_UnknownItem_AddsItToItsGroup()
    {
        using ReactiveList<Painted> source = [];
        using GroupedViewEngine<Painted, string> engine = new(source, static item => item.Color);

        engine.ItemRefreshed(0, new(Red));

        await Assert.That(engine.Count).IsEqualTo(1);
        await Assert.That(engine.ContainsKey(Red)).IsTrue();
    }

    /// <summary>A refresh keeps an item in its group while its key is unchanged and moves it when the key changed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemRefreshed_KnownItem_StaysOrMovesWithItsKey()
    {
        Painted item = new(Red);
        using ReactiveList<Painted> source = [item];
        using GroupedViewEngine<Painted, string> engine = new(source, static painted => painted.Color);
        Painted other = new(Blue);
        engine.ItemRefreshed(0, other);

        engine.ItemRefreshed(0, item);
        var stayed = engine.ContainsKey(Red);
        item.Color = Blue;
        engine.ItemRefreshed(0, item);

        await Assert.That(stayed).IsTrue();
        await Assert.That(engine.ContainsKey(Red)).IsFalse();
        await Assert.That(engine.GetItems(Blue).Count).IsEqualTo(1 + 1);
    }

    /// <summary>A replacement of an item the engine does not hold adds the new item, and a replacement with a new key moves it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ItemReplaced_UnknownOrReKeyedItem_AddsOrMovesTheCurrentItem()
    {
        Painted item = new(Red);
        using ReactiveList<Painted> source = [item];
        using GroupedViewEngine<Painted, string> engine = new(source, static painted => painted.Color);
        Painted stranger = new(Blue);
        Painted added = new(Blue);

        engine.ItemReplaced(0, stranger, added);
        engine.ItemReplaced(0, item, new(Blue));

        await Assert.That(engine.ContainsKey(Red)).IsFalse();
        await Assert.That(engine.GetItems(Blue).Count).IsEqualTo(1 + 1);
    }

    /// <summary>A batch large enough to be applied silently also silences a group created during it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BatchStarted_GroupCreatedDuringQuietBatch_RaisesOneResetAtTheEnd()
    {
        using ReactiveList<Painted> source = [];
        using GroupedViewEngine<Painted, string> engine = new(source, static painted => painted.Color) { ResetLimit = 0 };
        var raised = 0;
        ((INotifyCollectionChanged)engine.Groups).CollectionChanged += (_, _) => raised++;

        engine.BatchStarted(1);
        engine.ItemRefreshed(0, new(Red));
        var quietEvents = raised;
        engine.BatchEnded();

        await Assert.That(quietEvents).IsEqualTo(0);
        await Assert.That(raised).IsEqualTo(1);
    }

    /// <summary>An item that can change its group key.</summary>
    /// <param name="color">The key the item is grouped by.</param>
    private sealed class Painted(string color)
    {
        /// <summary>Gets or sets the key the item is grouped by.</summary>
        public string Color { get; set; } = color;
    }
}
