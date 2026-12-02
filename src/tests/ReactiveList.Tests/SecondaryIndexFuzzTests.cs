// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks <see cref="SecondaryIndex{T, TKey}"/> against a multiset model using generated operation sequences.</summary>
public sealed class SecondaryIndexFuzzTests
{
    /// <summary>The key modulus of the direct index tests.</summary>
    private const int KeyModulus = IndexModelRun<int>.KeyModulus;

    /// <summary>The key of the first holder.</summary>
    private const int OriginalKey = 1;

    /// <summary>The key a holder changes to.</summary>
    private const int ChangedKey = 2;

    /// <summary>Verifies int items, which collide heavily on both key and value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task IntItems_FollowMultisetModel()
    {
        var run = new IndexModelRun<int>(static i => i, static i => i % KeyModulus);
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }

    /// <summary>Verifies items with colliding hash codes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CollidingItems_FollowMultisetModel()
    {
        var run = new IndexModelRun<CollidingItem>(static i => new CollidingItem(i, i % KeyModulus), static c => c.Group);
        Check.Sample(FuzzSupport.Operations(), run.Execute, iter: FuzzSupport.DefaultIterations, print: FuzzSupport.Describe);
        return Task.CompletedTask;
    }

    /// <summary>Verifies that adding an item twice and removing it once leaves one indexed copy.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remove_OneOfTwoEqualItems_KeepsTheOther()
    {
        var index = new SecondaryIndex<int, int>(static i => i % KeyModulus);
        index.OnAdded(OriginalKey);
        index.OnAdded(OriginalKey);
        index.OnRemoved(OriginalKey);

        await Assert.That(index.Lookup(OriginalKey).ToArray()).IsEquivalentTo([OriginalKey]);
    }

    /// <summary>Verifies that removing an item whose key changed since it was added still cleans the index.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Remove_AfterKeyChanged_RemovesTheStaleEntry()
    {
        var holder = new KeyHolder { Key = OriginalKey };
        var index = new SecondaryIndex<KeyHolder, int>(static h => h.Key);
        index.OnAdded(holder);
        holder.Key = ChangedKey;
        index.OnRemoved(holder);

        await Assert.That(index.Lookup(OriginalKey).ToArray()).IsEmpty();
        await Assert.That(index.Lookup(ChangedKey).ToArray()).IsEmpty();
    }

    /// <summary>A mutable item that uses reference equality while exposing a changeable key.</summary>
    private sealed class KeyHolder
    {
        /// <summary>Gets or sets the indexed key.</summary>
        internal int Key { get; set; }
    }
}
