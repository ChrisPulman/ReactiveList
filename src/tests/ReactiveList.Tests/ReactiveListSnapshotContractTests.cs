// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Pins what <see cref="ReactiveList{T}.AsSpan"/> and <see cref="ReactiveList{T}.AsMemory"/> return while the list is mutated.</summary>
public class ReactiveListSnapshotContractTests
{
    /// <summary>The first value.</summary>
    private const int One = 1;

    /// <summary>The second value.</summary>
    private const int Two = 2;

    /// <summary>The third value.</summary>
    private const int Three = 3;

    /// <summary>The number of writer threads in the concurrency test.</summary>
    private const int WriterCount = 4;

    /// <summary>The number of operations each writer performs.</summary>
    private const int WriterOperations = 500;

    /// <summary>A memory region taken before a mutation keeps showing the old contents.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AsMemory_IsNotAffectedByLaterMutation()
    {
        using var list = new ReactiveList<int>([One, Two]);
        var before = list.AsMemory();

        list.Add(Three);
        _ = list.Remove(One);
        list.Clear();

        await Assert.That(before.ToArray()).IsEquivalentTo([One, Two], CollectionOrdering.Matching);
        await Assert.That(list.AsMemory().Length).IsEqualTo(0);
    }

    /// <summary>A span copied before a mutation keeps the old contents, and a new call sees the new contents.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AsSpan_ReflectsTheListOnlyAtTheTimeOfTheCall()
    {
        using var list = new ReactiveList<int>([One, Two]);

        var first = CopySpan(list);
        list.Add(Three);
        var second = CopySpan(list);

        await Assert.That(first).IsEquivalentTo([One, Two], CollectionOrdering.Matching);
        await Assert.That(second).IsEquivalentTo([One, Two, Three], CollectionOrdering.Matching);
    }

    /// <summary>Calls with no mutation in between share one snapshot, and a mutation replaces it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RepeatedCalls_ShareOneSnapshotUntilTheNextMutation()
    {
        using var list = new ReactiveList<int>([One, Two]);

        var first = list.AsMemory();
        var second = list.AsMemory();
        await Assert.That(first.Equals(second)).IsTrue();

        list.Add(Three);
        var third = list.AsMemory();
        await Assert.That(first.Equals(third)).IsFalse();
        await Assert.That(third.Length).IsEqualTo(Three);
    }

    /// <summary>A memory region stays readable after the list is disposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AsMemory_StaysReadableAfterDispose()
    {
        var list = new ReactiveList<int>([One, Two]);
        var before = list.AsMemory();

        list.Dispose();

        await Assert.That(before.ToArray()).IsEquivalentTo([One, Two], CollectionOrdering.Matching);
        await Assert.That(list.AsMemory().ToArray()).IsEquivalentTo([One, Two], CollectionOrdering.Matching);
    }

    /// <summary>Under concurrent writers every region read is a state the list really held, never a torn one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AsMemory_UnderConcurrentWriters_NeverShowsATornState()
    {
        using var list = new ReactiveList<int>();
        var torn = 0;
        var stop = false;
        var reader = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                var region = list.AsMemory().ToArray();
                if (region.Length % Two != 0)
                {
                    _ = Interlocked.Increment(ref torn);
                }
            }
        });

        var writers = new Task[WriterCount];
        for (var writer = 0; writer < writers.Length; writer++)
        {
            writers[writer] = Task.Run(() =>
            {
                for (var i = 0; i < WriterOperations; i++)
                {
                    list.AddRange([i, i]);
                }
            });
        }

        await Task.WhenAll(writers);
        Volatile.Write(ref stop, true);
        await reader;

        await Assert.That(torn).IsEqualTo(0);
        await Assert.That(list.AsMemory().Length).IsEqualTo(WriterCount * WriterOperations * Two);
    }

    /// <summary>Copies the current span so it can cross an await.</summary>
    /// <param name="list">The list.</param>
    /// <returns>The copy.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int[] CopySpan(ReactiveList<int> list) => list.AsSpan().ToArray();
}
