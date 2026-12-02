// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NET8_0_OR_GREATER || NETFRAMEWORK

namespace ReactiveList.Tests;

/// <summary>Contains unit tests for the QuaternaryDictionary extension methods in QuaternaryExtensions.</summary>
public sealed class QuaternaryDictionaryExtensionsTests
{
    /// <summary>The second key used by dictionary test data.</summary>
    private const int SecondEntryKey = 2;

    /// <summary>The third key used by dictionary test data.</summary>
    private const int ThirdEntryKey = 3;

    /// <summary>The fourth key used by dictionary test data.</summary>
    private const int FourthEntryKey = 4;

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

        ReadOnlyObservableCollection<KeyValuePair<int, string>>? result = null;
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

        await TestWaitHelpers.WaitForViewAsync(
            view,
            () => view.Items.Count == 1,
            () => dict.Add(1, "one"));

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

        await TestWaitHelpers.WaitForViewAsync(
            view,
            () => view.Items.Count == SecondEntryKey,
            () => _ = dict.Remove(SecondEntryKey));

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

        await TestWaitHelpers.WaitForViewAsync(
            view,
            () => view.Items.Count == SecondEntryKey,
            () => dict.Add(SecondEntryKey, new("Bob", "NYC")));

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

        await TestWaitHelpers.WaitForPropertyChangedAsync(
            view,
            nameof(view.Items),
            () => dict.Add(SecondEntryKey, new("Bob", "LA")));

        // Should still be only 1 item (Alice from NYC)
        await Assert.That(view.Items).HasSingleItem();
    }

    /// <summary>Verifies that CreateViewBySecondaryIndex with multiple keys updates when a matching entry is added later.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task CreateViewBySecondaryIndex_WithMultipleKeys_ShouldUpdateOnAdd()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        dict.Add(1, new(AliceName, "NYC"));

        using var view = dict.CreateViewBySecondaryIndex(CityIndexName, ["NYC", "LA"], Sequencer.Default, throttleMs: 50);

        await TestWaitHelpers.WaitForViewAsync(
            view,
            () => view.Items.Count == SecondEntryKey,
            () => dict.Add(SecondEntryKey, new("Bob", "LA")));

        await Assert.That(view.Items.Count).IsEqualTo(SecondEntryKey);
    }

    /// <summary>Verifies that CreateViewBySecondaryIndex with multiple keys drops an entry that is removed from the dictionary.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task CreateViewBySecondaryIndex_WithMultipleKeys_ShouldUpdateOnRemove()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        dict.Add(1, new(AliceName, "NYC"));
        dict.Add(SecondEntryKey, new("Bob", "LA"));

        using var view = dict.CreateViewBySecondaryIndex(CityIndexName, ["NYC", "LA"], Sequencer.Default, throttleMs: 50);

        await TestWaitHelpers.WaitForViewAsync(
            view,
            () => view.Items.Count == 1,
            () => _ = dict.Remove(SecondEntryKey));

        await Assert.That(view.Items).DoesNotContain(static kvp => kvp.Key == SecondEntryKey);
    }

    /// <summary>Verifies that a stream filter with no keys, or for an entry without a value, matches nothing.</summary>
    /// <returns>A task representing the asynchronous test operation.</returns>
    [Test]
    public async Task MatchesAnyDictionaryKey_NoKeysOrNullValue_MatchesNothing()
    {
        using var dict = new QuaternaryDictionary<int, TestPerson>();
        dict.AddValueIndex(CityIndexName, static p => p.City);
        SecondaryIndexFilterRequest<QuaternaryDictionary<int, TestPerson>, string> empty = new(dict, CityIndexName, null, []);
        SecondaryIndexFilterRequest<QuaternaryDictionary<int, TestPerson>, string> withKey = new(dict, CityIndexName, null, ["NYC"]);

        using (Assert.Multiple())
        {
            await Assert.That(QuaternaryExtensions.MatchesAnyDictionaryKey(new(1, new(AliceName, "NYC")), empty)).IsFalse();
            await Assert.That(QuaternaryExtensions.MatchesAnyDictionaryKey(new(1, null!), withKey)).IsFalse();
        }
    }

    /// <summary>Provides TestPerson.</summary>
    /// <param name="Name">The Name value.</param>
    /// <param name="City">The City value.</param>
    private sealed record TestPerson(string Name, string City);
}
#endif
