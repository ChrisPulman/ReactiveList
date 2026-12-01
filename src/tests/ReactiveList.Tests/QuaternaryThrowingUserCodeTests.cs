// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>User key selectors and equality code that throw in the middle of an operation must neither corrupt a sharded collection nor leave a change unannounced.</summary>
public sealed class QuaternaryThrowingUserCodeTests
{
    /// <summary>The name of the index used by the tests.</summary>
    private const string IndexName = "key";

    /// <summary>The message of the exception thrown by key selectors.</summary>
    private const string SelectorMessage = "selector";

    /// <summary>The value for which the key selector throws.</summary>
    private const int PoisonedValue = 3;

    /// <summary>The shared hash code that puts every item in one shard.</summary>
    private const int OneShard = 0;

    /// <summary>The name of the first item.</summary>
    private const string Alpha = "alpha";

    /// <summary>The name of the item that a removal asks for.</summary>
    private const string Wanted = "wanted";

    /// <summary>The name of the second kept item.</summary>
    private const string Beta = "beta";

    /// <summary>The name of the last item, which fails.</summary>
    private const string Gamma = "gamma";

    /// <summary>A single item whose key selector throws is stored, counted and announced, and the exception reaches the caller.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_Add_WhenKeySelectorThrows_CommitsCountAndAnnouncesTheItem()
    {
        using var list = new QuaternaryList<int>();
        list.AddIndex(IndexName, Selector);
        using var replica = new VersionedListReplica<int>(list);

        Action add = () => list.Add(PoisonedValue);

        await Assert.That(add).Throws<InvalidOperationException>();
        await Assert.That(list.Count).IsEqualTo(Contents(list).Length);
        await Assert.That(list.Count).IsEqualTo(1);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().SequenceEqual(Contents(list)));
    }

    /// <summary>A batch that stops at an item whose key selector throws keeps the count equal to the contents and announces what was stored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_AddRange_WhenKeySelectorThrows_KeepsCountEqualToContentsAndAnnounces()
    {
        using var list = new QuaternaryList<int>();
        list.AddIndex(IndexName, Selector);
        using var replica = new VersionedListReplica<int>(list);

        Action add = () => list.AddRange([1, PoisonedValue, TestData.TestValueFive]);

        await Assert.That(add).Throws<InvalidOperationException>();
        await Assert.That(list.Count).IsEqualTo(Contents(list).Length);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().Order().SequenceEqual(Contents(list).Order()));
    }

    /// <summary>A removal whose key selector throws is still counted and announced.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_Remove_WhenKeySelectorThrows_CommitsCountAndAnnouncesTheRemoval()
    {
        var failOn = -1;
        using var list = new QuaternaryList<int>();
        list.AddIndex(IndexName, value => value == failOn ? throw new InvalidOperationException(SelectorMessage) : value);
        list.Add(PoisonedValue);
        using var replica = new VersionedListReplica<int>(list);
        failOn = PoisonedValue;

        Action remove = () => _ = list.Remove(PoisonedValue);

        await Assert.That(remove).Throws<InvalidOperationException>();
        await Assert.That(list.Count).IsEqualTo(0);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().Length == 0);
    }

    /// <summary>A hash code that throws part-way through a range removal leaves the shard intact and the count equal to the contents.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_RemoveRange_WhenHashingThrowsPartWay_KeepsTheShardIntact()
    {
        ThrowingEqualityItem[] items = [new(Alpha, OneShard), new(Wanted, OneShard), new(Beta, OneShard), new(Gamma, OneShard)];
        using var list = new QuaternaryList<ThrowingEqualityItem>();
        list.AddRange(items);
        using var replica = new VersionedListReplica<ThrowingEqualityItem>(list);
        items[^1].Failure.OnHash = true;

        Action remove = () => list.RemoveRange([new ThrowingEqualityItem(Wanted, OneShard)]);

        await Assert.That(remove).Throws<InvalidOperationException>();
        await Assert.That(list.Count).IsEqualTo(Contents(list).Length);
        await Assert.That(Names(Contents(list))).IsEquivalentTo([Alpha, Beta, Gamma], CollectionOrdering.Matching);
        await TestWaitHelpers.WaitUntilAsync(() => Names(replica.Snapshot()).SequenceEqual(Names(Contents(list))));
    }

    /// <summary>A key whose hash code throws part-way through a key removal keeps the count equal to the contents and announces the removed entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_RemoveKeys_WhenHashingThrowsPartWay_KeepsCountEqualToContentsAndAnnounces()
    {
        ThrowingEqualityItem[] keys = [new(Alpha), new(Beta), new(Gamma)];
        using var dictionary = new QuaternaryDictionary<ThrowingEqualityItem, int>();
        dictionary.AddRange([new(keys[0], 1), new(keys[1], TestData.TestValueTwo), new(keys[2], TestData.TestValueThree)]);
        using var replica = new VersionedListReplica<KeyValuePair<ThrowingEqualityItem, int>>(dictionary);
        keys[1].Failure.OnHash = true;

        Action remove = () => dictionary.RemoveKeys([keys[0], keys[1]]);

        await Assert.That(remove).Throws<InvalidOperationException>();
        await Assert.That(dictionary.Count).IsEqualTo(Contents(dictionary).Length);
        await Assert.That(dictionary.Count).IsEqualTo(TestData.TestValueTwo);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().Length == dictionary.Count);
    }

    /// <summary>A value whose key selector throws during an update is stored, counted and announced.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_AddOrUpdate_WhenKeySelectorThrows_CommitsAndAnnounces()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        dictionary.AddValueIndex(IndexName, Selector);
        using var replica = new VersionedDictionaryReplica(dictionary);

        Action add = () => dictionary.AddOrUpdate(1, PoisonedValue);

        await Assert.That(add).Throws<InvalidOperationException>();
        await Assert.That(dictionary.Count).IsEqualTo(Contents(dictionary).Length);
        await Assert.That(dictionary.Count).IsEqualTo(1);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().SequenceEqual(Contents(dictionary)));
    }

    /// <summary>A batch that stops at a value whose key selector throws keeps the count equal to the contents and announces what was stored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_AddRange_WhenKeySelectorThrows_KeepsCountEqualToContentsAndAnnounces()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        dictionary.AddValueIndex(IndexName, Selector);
        using var replica = new VersionedDictionaryReplica(dictionary);

        Action add = () => dictionary.AddRange([new(1, 1), new(TestData.TestValueTwo, PoisonedValue), new(TestData.TestValueFive, 1)]);

        await Assert.That(add).Throws<InvalidOperationException>();
        await Assert.That(dictionary.Count).IsEqualTo(Contents(dictionary).Length);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().SequenceEqual(Contents(dictionary).OrderBy(static pair => pair.Key)));
    }

    /// <summary>A predicate removal whose key selector throws keeps the count equal to the contents and announces the removed entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_RemoveMany_WhenKeySelectorThrows_KeepsCountEqualToContentsAndAnnounces()
    {
        var failOn = -1;
        using var dictionary = new QuaternaryDictionary<int, int>();
        dictionary.AddValueIndex(IndexName, value => value == failOn ? throw new InvalidOperationException(SelectorMessage) : value);
        dictionary.AddRange([new(1, 1), new(TestData.TestValueTwo, TestData.TestValueTwo), new(TestData.TestValueFive, PoisonedValue), new(TestData.TestValueSix, TestData.TestValueFour)]);
        using var replica = new VersionedDictionaryReplica(dictionary);
        failOn = PoisonedValue;

        Action remove = () => _ = dictionary.RemoveMany(static _ => true);

        await Assert.That(remove).Throws<InvalidOperationException>();
        await Assert.That(dictionary.Count).IsEqualTo(Contents(dictionary).Length);
        await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().SequenceEqual(Contents(dictionary).OrderBy(static pair => pair.Key)));
    }

    /// <summary>Copies what the shards really hold; unlike ToArray it does not trust the cached count.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="list">The list.</param>
    /// <returns>The contents.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T[] Contents<T>(QuaternaryList<T> list)
        where T : notnull => list.CopyVersioned(out _);

    /// <summary>Copies what the shards really hold; unlike ToArray it does not trust the cached count.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="dictionary">The dictionary.</param>
    /// <returns>The contents.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static KeyValuePair<TKey, TValue>[] Contents<TKey, TValue>(QuaternaryDictionary<TKey, TValue> dictionary)
        where TKey : notnull => dictionary.CopyVersioned(out _);

    /// <summary>A key selector that throws for one value.</summary>
    /// <param name="value">The value to key.</param>
    /// <returns>The key.</returns>
    /// <exception cref="InvalidOperationException">The value is the poisoned one.</exception>
    private static int Selector(int value) => value == PoisonedValue ? throw new InvalidOperationException(SelectorMessage) : value;

    /// <summary>Projects the names of items.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The names in order.</returns>
    private static string[] Names(ThrowingEqualityItem[] items) => [.. items.Select(static item => item.Name).Order(StringComparer.Ordinal)];
}
