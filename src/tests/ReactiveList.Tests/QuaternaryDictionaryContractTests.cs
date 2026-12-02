// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the interface members of <see cref="QuaternaryDictionary{TKey, TValue}"/> and the span append of <see cref="QuadList{T}"/>.</summary>
public class QuaternaryDictionaryContractTests
{
    /// <summary>The key of the entry added by the enumerator test.</summary>
    private const int EntryKey = 7;

    /// <summary>A removed collection-changed handler no longer receives events.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CollectionChanged_RemovedHandler_ReceivesNothing()
    {
        using QuaternaryDictionary<int, string> dictionary = new();
        var raised = 0;
        NotifyCollectionChangedEventHandler handler = (_, _) => Interlocked.Increment(ref raised);
        dictionary.CollectionChanged += handler;
        dictionary.CollectionChanged -= handler;

        dictionary.Add(1, "one");
        dictionary.Add(EntryKey, "seven");

        await Assert.That(Volatile.Read(ref raised)).IsEqualTo(0);
    }

    /// <summary>The dictionary is writable and enumerates through the non-generic interface.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsReadOnlyAndNonGenericEnumeration_ReportTheContents()
    {
        using QuaternaryDictionary<int, string> dictionary = new();
        dictionary.Add(EntryKey, "seven");
        IEnumerable enumerable = dictionary;
        List<object> entries = [];

        foreach (var entry in enumerable)
        {
            entries.Add(entry);
        }

        await Assert.That(dictionary.IsReadOnly).IsFalse();
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(((KeyValuePair<int, string>)entries[0]).Key).IsEqualTo(EntryKey);
    }

    /// <summary>Appending a span adds its items and an empty span changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuadListAddRange_Span_AppendsItems()
    {
        QuadList<int> list = [];
        ReadOnlySpan<int> items = [1, EntryKey];
        list.AddRange(in items);
        list.AddRange(ReadOnlySpan<int>.Empty);

        await Assert.That(list.Count).IsEqualTo(items.Length);
        await Assert.That(list[1]).IsEqualTo(EntryKey);
    }
}
