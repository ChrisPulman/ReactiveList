// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how the sequence of included entries copes with entries that its bookkeeping no longer holds, and how entries compare.</summary>
public class LiveSequenceTests
{
    /// <summary>The binding every test uses: every item passes and is exposed as it is.</summary>
    private static readonly LiveBinding<LiveQueryRow, LiveQueryRow> Binding = new(Pass, EqualityComparer<LiveQueryRow>.Default, null);

    /// <summary>Removing an entry that is marked included but is not in the sequence only clears its mark.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remove_EntryMissingFromTheSequence_ClearsTheMark()
    {
        var sequence = new LiveSequence<LiveQueryRow, LiveQueryRow>(null, 0, -1, null);
        var entry = Binding.CreateEntry(new(0, 0, 0));
        entry.Included = true;

        sequence.Remove(entry, 0);

        await Assert.That(entry.Included).IsFalse();
        await Assert.That(sequence.Target.Count).IsEqualTo(0);
    }

    /// <summary>The occurrence comparer matches entries that hold the same source item instance, not equal copies.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OccurrenceComparer_MatchesTheSameInstanceOnly()
    {
        var comparer = Binding.Occurrence!;
        var row = new LiveQueryRow(0, 0, 0);
        var entry = Binding.CreateEntry(row);

        await Assert.That(comparer.Equals(entry, entry)).IsTrue();
        await Assert.That(comparer.Equals(entry, Binding.CreateEntry(row))).IsTrue();
        await Assert.That(comparer.Equals(entry, Binding.CreateEntry(row with { }))).IsFalse();
        await Assert.That(comparer.GetHashCode(entry)).IsEqualTo(comparer.GetHashCode(Binding.CreateEntry(row)));
        await Assert.That(comparer.Equals(entry, null)).IsFalse();
        await Assert.That(comparer.Equals(null, entry)).IsFalse();
    }

    /// <summary>A binding over a value type has no occurrence comparer, because the search by value already finds the occurrence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OccurrenceComparer_ValueTypeSource_IsAbsent()
    {
        var binding = new LiveBinding<KeyValuePair<int, int>, KeyValuePair<int, int>>(PassPair, LiveKeyValueComparer<int, int>.Instance, null);

        await Assert.That(binding.Occurrence).IsNull();
    }

    /// <summary>Replacing an entry that is marked included but is not in the sequence inserts the replacement.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Replace_EntryMissingFromTheSequence_InsertsTheReplacement()
    {
        var sequence = new LiveSequence<LiveQueryRow, LiveQueryRow>(null, 0, -1, null);
        var old = Binding.CreateEntry(new(0, 0, 0));
        old.Included = true;
        var replacement = Binding.CreateEntry(new(1, 0, 0));
        _ = replacement.Evaluate();

        sequence.Replace(old, replacement, 0, revalidate: false, replacementPasses: true);

        await Assert.That(old.Included).IsFalse();
        await Assert.That(replacement.Included).IsTrue();
        await Assert.That(sequence.Target.Select(static r => r.Id)).IsEquivalentTo([1], CollectionOrdering.Matching);
    }

    /// <summary>Entries that name equal source items are equal and hash alike.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Entries_WithEqualSourceItems_AreEqualAndHashAlike()
    {
        var first = Binding.CreateEntry(new(0, 0, 0));
        var second = Binding.CreateEntry(new(0, 0, 0));
        var other = Binding.CreateEntry(new(1, 0, 0));

        object? nothing = null;
        var firstHash = first.GetHashCode();
        var secondHash = second.GetHashCode();

        await Assert.That(first.Equals((object)second)).IsTrue();
        await Assert.That(first.Equals((object)other)).IsFalse();
        await Assert.That(first.Equals(nothing)).IsFalse();
        await Assert.That(firstHash).IsEqualTo(secondHash);
    }

    /// <summary>Dictionary entries hash by key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Entries_OfDictionaryItems_HashByKey()
    {
        var binding = new LiveBinding<KeyValuePair<int, int>, KeyValuePair<int, int>>(PassPair, LiveKeyValueComparer<int, int>.Instance, null);
        var first = binding.CreateEntry(new(1, 1));
        var second = binding.CreateEntry(new(1, 1));

        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(first.Equals(second)).IsTrue();
    }

    /// <summary>Exposes an item as it is.</summary>
    /// <param name="raw">The item.</param>
    /// <param name="value">Receives the item.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool Pass(LiveQueryRow raw, out LiveQueryRow value)
    {
        value = raw;
        return true;
    }

    /// <summary>Exposes a dictionary entry as it is.</summary>
    /// <param name="raw">The entry.</param>
    /// <param name="value">Receives the entry.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool PassPair(KeyValuePair<int, int> raw, out KeyValuePair<int, int> value)
    {
        value = raw;
        return true;
    }
}
