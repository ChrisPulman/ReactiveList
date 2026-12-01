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

        list.Add(ViewFuzzSupport.Sentinel);
        var finalDivisor = currentDivisor;
        await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Sorted(view.Items).SequenceEqual(ViewFuzzSupport.Sorted(list.Where(item => item % finalDivisor != 0))));

        await Assert.That(ViewFuzzSupport.Copy(view.Items)).IsEquivalentTo(list.Where(item => item % finalDivisor != 0).ToArray(), CollectionOrdering.Matching);
    }
}
