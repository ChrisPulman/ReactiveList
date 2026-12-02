// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Model-based fuzz tests for the grouped view.</summary>
public class GroupedReactiveViewFuzzTests
{
    /// <summary>The number of generated cases per immediate property.</summary>
    private const int Iterations = 150;

    /// <summary>The number of generated cases per throttled property.</summary>
    private const int ThrottledIterations = 25;

    /// <summary>The longest generated mutation sequence.</summary>
    private const int MaxOps = 25;

    /// <summary>The coalescing window for throttled cases, in milliseconds.</summary>
    private const int ThrottleMilliseconds = 5;

    /// <summary>The number of groups.</summary>
    private const int GroupCount = 3;

    /// <summary>Groups hold the same members as a brute-force grouping when notifications are applied immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task GroupedView_Immediate_ConvergesToGroupedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => RunAsync(initial, ops, TimeSpan.Zero, Sequencer.Immediate),
            iter: Iterations,
            threads: 1);

    /// <summary>Groups converge when a throttle window coalesces changes on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task GroupedView_Throttled_ConvergesToGroupedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => RunAsync(initial, ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default),
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>Applies the mutations and checks the groups against the source.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task RunAsync(int[] initial, ViewFuzzOp[] ops, TimeSpan throttle, ISequencer scheduler)
    {
        using var list = new ReactiveList<int>();
        list.AddRange(initial);
        using var view = new GroupedReactiveView<int, int>(list, static item => item % GroupCount, scheduler, throttle);

        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(list, op);
        }

        list.Add(ViewFuzzSupport.Sentinel);

        // The view changes on its scheduler thread, so wait for every group, not only the one that holds the last item written.
        var expected = list.ToArray().GroupBy(static item => item % GroupCount).ToDictionary(static group => group.Key, ViewFuzzSupport.Sorted);
        await ViewFuzzSupport.SettleAsync(() => Matches(view, expected));

        await Assert.That(view.Count).IsEqualTo(expected.Count);
        foreach (var pair in expected)
        {
            await Assert.That(view.ContainsKey(pair.Key)).IsTrue();
            await Assert.That(ViewFuzzSupport.Sorted(view[pair.Key])).IsEquivalentTo(pair.Value, CollectionOrdering.Matching);
        }

        await Assert.That(view.Groups.Count).IsEqualTo(expected.Count);
    }

    /// <summary>Checks that the view holds exactly the expected groups and members.</summary>
    /// <param name="view">The view.</param>
    /// <param name="expected">The sorted members of each expected group.</param>
    /// <returns><see langword="true"/> when the view matches.</returns>
    private static bool Matches(GroupedReactiveView<int, int> view, Dictionary<int, int[]> expected)
    {
        if (view.Count != expected.Count)
        {
            return false;
        }

        foreach (var pair in expected)
        {
            if (!view.TryGetValue(pair.Key, out var members) || !ViewFuzzSupport.Sorted(members).SequenceEqual(pair.Value))
            {
                return false;
            }
        }

        return true;
    }
}
