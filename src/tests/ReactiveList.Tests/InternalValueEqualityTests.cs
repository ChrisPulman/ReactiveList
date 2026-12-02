// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the equality members of the internal counters and comparers.</summary>
public class InternalValueEqualityTests
{
    /// <summary>The capacity of the counts used by the tests.</summary>
    private const int Capacity = 4;

    /// <summary>The text used as both key and value.</summary>
    private const string Text = "text";

    /// <summary>Counts compare by their arrays and the hash code is stable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PooledItemCounts_Equality_ComparesTheBackingArrays()
    {
        var first = PooledItemCounts<int>.Create(Capacity);
        var second = PooledItemCounts<int>.Create(Capacity);
        try
        {
            using (Assert.Multiple())
            {
                await Assert.That(first.Equals(first)).IsTrue();
                await Assert.That(first.Equals((object)first)).IsTrue();
                await Assert.That(first.Equals(second)).IsFalse();
                await Assert.That(first.Equals("other")).IsFalse();
                await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
            }
        }
        finally
        {
            first.Dispose();
            second.Dispose();
        }
    }

    /// <summary>Shard counters compare by their version and the hash code is stable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ShardCounter_Equality_ComparesTheVersion()
    {
        ShardCounter first = default;
        ShardCounter second = default;
        second.BumpVersion();

        using (Assert.Multiple())
        {
            await Assert.That(first.Equals(first)).IsTrue();
            await Assert.That(first.Equals((object)first)).IsTrue();
            await Assert.That(first.Equals(second)).IsFalse();
            await Assert.That(first.Equals("other")).IsFalse();
            await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        }
    }

    /// <summary>The key-value comparer hashes equal entries alike, including entries with null values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task KeyValueItemComparer_GetHashCode_MatchesForEqualEntries()
    {
        var comparer = KeyValueItemComparer<string, string>.Instance;
        KeyValuePair<string, string> entry = new(Text, Text);
        KeyValuePair<string, string> same = new(Text, Text);
        KeyValuePair<string, string> withoutValue = new(Text, null!);
        KeyValuePair<string, string> withoutKey = new(null!, Text);

        using (Assert.Multiple())
        {
            await Assert.That(comparer.GetHashCode(entry)).IsEqualTo(comparer.GetHashCode(same));
            await Assert.That(comparer.GetHashCode(withoutValue)).IsNotEqualTo(comparer.GetHashCode(entry));
            await Assert.That(comparer.GetHashCode(withoutKey)).IsNotEqualTo(comparer.GetHashCode(entry));
            await Assert.That(comparer.Equals(entry, same)).IsTrue();
            await Assert.That(comparer.Equals(entry, withoutValue)).IsFalse();
        }
    }
}
