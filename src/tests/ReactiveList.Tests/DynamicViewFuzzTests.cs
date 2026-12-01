// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Model-based fuzz tests for the dynamic filtered view with filter changes interleaved between mutations.</summary>
public class DynamicViewFuzzTests
{
    /// <summary>The number of generated cases per immediate property.</summary>
    private const int Iterations = 150;

    /// <summary>The number of generated cases per throttled property.</summary>
    private const int ThrottledIterations = 25;

    /// <summary>The longest generated mutation sequence.</summary>
    private const int MaxOps = 25;

    /// <summary>The coalescing window for throttled cases, in milliseconds.</summary>
    private const int ThrottleMilliseconds = 5;

    /// <summary>A filter change is generated for every operation whose second number is a multiple of this.</summary>
    private const int FilterChangePeriod = 3;

    /// <summary>The smallest divisor a generated filter rejects.</summary>
    private const int DivisorBase = 2;

    /// <summary>The number of distinct divisors a generated filter rejects.</summary>
    private const int DivisorSpan = 5;

    /// <summary>A sentinel that passes every generated filter.</summary>
    private const int MatchingSentinel = 1009;

    /// <summary>The dynamic filtered view follows both source mutations and filter changes when applied immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicFilteredView_Immediate_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => RunAsync(initial, ops, TimeSpan.Zero, Sequencer.Immediate),
            iter: Iterations,
            threads: 1);

    /// <summary>The dynamic filtered view converges when a throttle window coalesces changes on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicFilteredView_Throttled_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => RunAsync(initial, ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default),
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>A dynamic view over a reactive list follows both source mutations and filter changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicReactiveView_OverReactiveList_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new ReactiveList<int>();
                list.AddRange(initial);
                await RunUnorderedAsync(list, op => ViewFuzzSupport.Apply(list, op), ops, TimeSpan.Zero, Sequencer.Immediate);
            },
            iter: Iterations,
            threads: 1);

    /// <summary>A dynamic view over a quaternary list follows both source mutations and filter changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicReactiveView_OverQuaternaryList_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new QuaternaryList<int>();
                list.AddRange(initial);
                await RunUnorderedAsync(list, op => ViewFuzzSupport.Apply(list, op), ops, TimeSpan.Zero, Sequencer.Immediate);
            },
            iter: Iterations,
            threads: 1);

    /// <summary>A throttled dynamic view over a quaternary list converges on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicReactiveView_OverQuaternaryList_Throttled_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new QuaternaryList<int>();
                list.AddRange(initial);
                await RunUnorderedAsync(list, op => ViewFuzzSupport.Apply(list, op), ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default);
            },
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>Applies the mutations and filter changes and checks the view against the source.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task RunAsync(int[] initial, ViewFuzzOp[] ops, TimeSpan throttle, ISequencer scheduler)
    {
        using var list = new ReactiveList<int>();
        list.AddRange(initial);
        var currentDivisor = DivisorBase;
        using var filters = new BehaviorSignal<Func<int, bool>>(static item => item % DivisorBase != 0);
        using var view = new DynamicFilteredReactiveView<int>(list, filters, scheduler, throttle);

        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(list, op);
            if (op.B % FilterChangePeriod != 0)
            {
                continue;
            }

            currentDivisor = DivisorBase + (op.A % DivisorSpan);
            var divisor = currentDivisor;
            filters.OnNext(item => item % divisor != 0);
        }

        var snapshot = await ViewFuzzSupport.CaptureAfterDrainAsync(view, view.Items, MatchingSentinel, () => list.Add(MatchingSentinel));
        var expected = list.Where(item => item % currentDivisor != 0).ToArray();
        await Assert.That(snapshot).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Applies the mutations and filter changes to a dynamic view and checks its items against the source, ignoring order.</summary>
    /// <param name="source">The source the view observes.</param>
    /// <param name="mutate">Applies one mutation to the source.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task RunUnorderedAsync(
        IReactiveSource<int> source,
        Action<ViewFuzzOp> mutate,
        ViewFuzzOp[] ops,
        TimeSpan throttle,
        ISequencer scheduler)
    {
        var currentDivisor = DivisorBase;
        using var filters = new BehaviorSignal<Func<int, bool>>(static item => item % DivisorBase != 0);
        using var view = new DynamicReactiveView<int>(source, filters, throttle, scheduler);

        foreach (var op in ops)
        {
            mutate(op);
            if (op.B % FilterChangePeriod != 0)
            {
                continue;
            }

            currentDivisor = DivisorBase + (op.A % DivisorSpan);
            var divisor = currentDivisor;
            filters.OnNext(item => item % divisor != 0);
        }

        var finalDivisor = currentDivisor;
        await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Sorted(view.Items).SequenceEqual(ViewFuzzSupport.Sorted(source.ToArray().Where(item => item % finalDivisor != 0))));
    }
}
