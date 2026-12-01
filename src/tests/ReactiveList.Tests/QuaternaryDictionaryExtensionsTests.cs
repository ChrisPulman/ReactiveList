// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NET8_0_OR_GREATER || NETFRAMEWORK
using System.Collections.Generic;
using System.Threading.Tasks;
#if REACTIVELIST_REACTIVE
using ReactiveList.Reactive;
using ReactiveList.Reactive.Collections;
#else
using ReactiveList;
using ReactiveList.Collections;
#endif
using TUnit.Core;

namespace ReactiveList.Tests;

/// <summary>Contains unit tests for the QuaternaryDictionary extension methods in QuaternaryExtensions.</summary>
public class QuaternaryDictionaryExtensionsTests
{
    /// <summary>The second key used by dictionary test data.</summary>
    private const int SecondEntryKey = 2;

    /// <summary>The third key used by dictionary test data.</summary>
    private const int ThirdEntryKey = 3;

    /// <summary>The fourth key used by dictionary test data.</summary>
    private const int FourthEntryKey = 4;

    /// <summary>The delay used to allow throttled view updates to complete.</summary>
    private const int ViewUpdateDelayMilliseconds = 200;

    /// <summary>The first person name used by the test data.</summary>
    private const string AliceName = "Alice";

    /// <summary>The name of the secondary index that groups people by city.</summary>
    private const string CityIndexName = "ByCity";

    /// <summary>The textual value associated with the third key.</summary>
    private const string ThreeText = "three";

    /// <summary>Verifies that CreateView returns a view with all items when no filter is applied.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateView_WithoutFilter_ShouldContainAllItems()
    {
        using var dict = new QuaternaryDictionary<int, string>();
        dict.AddRange([
            new KeyValuePair<int, string>(1, "one"),
            new KeyValuePair<int, string>(SecondEntryKey, "two"),
            new KeyValuePair<int, string>(ThirdEntryKey, ThreeText)
        ]);

        using var view = dict.CreateView(Sequencer.Default, throttleMs: 10);

        await Assert.That(view.Items.Count).IsEqualTo(ThirdEntryKey);
    }

    /// <summary>Verifies that CreateView with filter returns only matching items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateView_WithFilter_ShouldContainOnlyMatchingItems()
    {
        using var dict = new QuaternaryDictionary<int, string>();
        dict.AddRange([
            new KeyValuePair<int, string>(1, "one"),
            new KeyValuePair<int, string>(SecondEntryKey, "two"),
            new KeyValuePair<int, string>(ThirdEntryKey, ThreeText)
        ]);

        using var view = dict.CreateView(static kvp => kvp.Value.Length == 3, Sequencer.Default, throttleMs: 10);

        await Assert.That(view.Items.Count).IsEqualTo(SecondEntryKey);
        await Assert.That(view.Items).Contains(static kvp => kvp.Value == "one");
        await Assert.That(view.Items).Contains(static kvp => kvp.Value == "two");
    }

    /// <summary>Verifies that CreateViewBySecondaryIndex filters items by the secondary value index key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateViewBySecondaryIndex_ShouldFilterByKey()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        dict.AddRange([
            new KeyValuePair<int, TestPerson>(1, new TestPerson(AliceName, "NYC")),
            new KeyValuePair<int, TestPerson>(SecondEntryKey, new TestPerson("Bob", "LA")),
            new KeyValuePair<int, TestPerson>(ThirdEntryKey, new TestPerson("Charlie", "NYC"))
        ]);

        using var view = dict.CreateViewBySecondaryIndex<int, TestPerson, string>(CityIndexName, "NYC", Sequencer.Default, throttleMs: 10);

        await Assert.That(view.Items.Count).IsEqualTo(SecondEntryKey);
        await Assert.That(view.Items).All(static kvp => kvp.Value.City == "NYC");
    }

    /// <summary>Verifies that CreateViewBySecondaryIndex with multiple keys includes items matching any key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateViewBySecondaryIndex_WithMultipleKeys_ShouldIncludeAllMatches()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        dict.AddRange([
            new KeyValuePair<int, TestPerson>(1, new TestPerson(AliceName, "NYC")),
            new KeyValuePair<int, TestPerson>(SecondEntryKey, new TestPerson("Bob", "LA")),
            new KeyValuePair<int, TestPerson>(ThirdEntryKey, new TestPerson("Charlie", "Chicago")),
            new KeyValuePair<int, TestPerson>(FourthEntryKey, new TestPerson("Diana", "NYC"))
        ]);

        using var view = dict.CreateViewBySecondaryIndex(CityIndexName, ["NYC", "LA"], Sequencer.Default, throttleMs: 10);

        await Assert.That(view.Items.Count).IsEqualTo(ThirdEntryKey);
    }

    /// <summary>Verifies that ToProperty sets the property correctly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToProperty_ShouldSetProperty()
    {
        using var dict = new QuaternaryDictionary<int, string>();
        dict.AddRange([
            new KeyValuePair<int, string>(1, "one"),
            new KeyValuePair<int, string>(SecondEntryKey, "two"),
            new KeyValuePair<int, string>(ThirdEntryKey, ThreeText)
        ]);

        System.Collections.ObjectModel.ReadOnlyObservableCollection<KeyValuePair<int, string>>? result = null;
        using var view = dict.CreateView(Sequencer.Default, throttleMs: 10)
            .ToProperty(x => result = x);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(ThirdEntryKey);
    }

    /// <summary>Verifies that ReactiveView updates when items are added to the source dictionary.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task ReactiveView_ShouldUpdateOnAdd()
    {
        using var dict = new QuaternaryDictionary<int, string>();
        using var view = dict.CreateView(Sequencer.Default, throttleMs: 50);

        dict.Add(1, "one");

        // Wait for throttle + processing
        await Task.Delay(ViewUpdateDelayMilliseconds);

        await Assert.That(view.Items).HasSingleItem();
        await Assert.That(view.Items).Contains(static kvp => kvp.Key == 1 && kvp.Value == "one");
    }

    /// <summary>Verifies that ReactiveView updates when items are removed from the source dictionary.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task ReactiveView_ShouldUpdateOnRemove()
    {
        using var dict = new QuaternaryDictionary<int, string>();
        dict.AddRange([
            new KeyValuePair<int, string>(1, "one"),
            new KeyValuePair<int, string>(SecondEntryKey, "two"),
            new KeyValuePair<int, string>(ThirdEntryKey, ThreeText)
        ]);

        using var view = dict.CreateView(Sequencer.Default, throttleMs: 50);

        // Initial state
        await Assert.That(view.Items.Count).IsEqualTo(ThirdEntryKey);

        _ = dict.Remove(SecondEntryKey);

        // Wait for throttle + processing
        await Task.Delay(ViewUpdateDelayMilliseconds);

        await Assert.That(view.Items.Count).IsEqualTo(SecondEntryKey);
        await Assert.That(view.Items).DoesNotContain(static kvp => kvp.Key == SecondEntryKey);
    }

    /// <summary>Verifies that CreateViewBySecondaryIndex updates when new matching items are added.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task CreateViewBySecondaryIndex_ShouldUpdateOnAdd()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        dict.Add(1, new(AliceName, "NYC"));

        using var view = dict.CreateViewBySecondaryIndex<int, TestPerson, string>(CityIndexName, "NYC", Sequencer.Default, throttleMs: 50);

        await Assert.That(view.Items).HasSingleItem();

        dict.Add(SecondEntryKey, new("Bob", "NYC"));

        // Wait for throttle + processing
        await Task.Delay(ViewUpdateDelayMilliseconds);

        await Assert.That(view.Items.Count).IsEqualTo(SecondEntryKey);
    }

    /// <summary>Verifies that CreateViewBySecondaryIndex doesn't include non-matching items when added.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task CreateViewBySecondaryIndex_ShouldNotIncludeNonMatchingItems()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        dict.Add(1, new(AliceName, "NYC"));

        using var view = dict.CreateViewBySecondaryIndex<int, TestPerson, string>(CityIndexName, "NYC", Sequencer.Default, throttleMs: 50);

        await Assert.That(view.Items).HasSingleItem();

        dict.Add(SecondEntryKey, new("Bob", "LA"));

        // Wait for throttle + processing
        await Task.Delay(ViewUpdateDelayMilliseconds);

        // Should still be only 1 item (Alice from NYC)
        await Assert.That(view.Items).HasSingleItem();
    }

    /// <summary>Provides TestPerson.</summary>
    /// <param name="Name">The Name value.</param>
    /// <param name="City">The City value.</param>
    private sealed record TestPerson(string Name, string City);
}
#endif
