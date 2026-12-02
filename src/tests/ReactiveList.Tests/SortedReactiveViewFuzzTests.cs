// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Model-based fuzz tests for the sorted view.</summary>
public class SortedReactiveViewFuzzTests
{
    /// <summary>The number of generated cases per immediate property.</summary>
    private const int Iterations = 150;

    /// <summary>The number of generated cases per throttled property.</summary>
    private const int ThrottledIterations = 25;

    /// <summary>The longest generated mutation sequence.</summary>
    private const int MaxOps = 25;

    /// <summary>The coalescing window for throttled cases, in milliseconds.</summary>
    private const int ThrottleMilliseconds = 5;

    /// <summary>The number of distinct sort keys, so distinct items often compare equal.</summary>
    private const int KeyCount = 4;

    /// <summary>Sorts by a coarse key so distinct items can compare as equal.</summary>
    private static readonly Comparer<int> CoarseComparer = Comparer<int>.Create(static (x, y) => (x % KeyCount).CompareTo(y % KeyCount));

    /// <summary>The view is ordered by the comparer and holds exactly the source items when notifications are applied immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task SortedView_Immediate_ConvergesToSortedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => RunAsync(initial, ops, TimeSpan.Zero, Sequencer.Immediate),
            iter: Iterations,
            threads: 1);

    /// <summary>The view converges when a throttle window coalesces changes on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task SortedView_Throttled_ConvergesToSortedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => RunAsync(initial, ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default),
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>Applies the mutations and checks the view against the source.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task RunAsync(int[] initial, ViewFuzzOp[] ops, TimeSpan throttle, ISequencer scheduler)
    {
        using var list = new ReactiveList<int>();
        list.AddRange(initial);
        using var view = new SortedReactiveView<int>(list, CoarseComparer, scheduler, throttle);

        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(list, op);
        }

        list.Add(ViewFuzzSupport.Sentinel);

        // The view changes on its scheduler thread and the sentinel sorts ahead of other items, so it can show before the rest. Wait for every item.
        var expected = ViewFuzzSupport.Sorted(list);
        await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Sorted(view.Items).SequenceEqual(expected));

        var items = ViewFuzzSupport.Copy(view.Items);
        await Assert.That(ViewFuzzSupport.Sorted(items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        for (var i = 1; i < items.Length; i++)
        {
            await Assert.That(CoarseComparer.Compare(items[i - 1], items[i])).IsLessThanOrEqualTo(0);
        }
    }
}
