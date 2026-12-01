// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Model-based fuzz tests for the filtered views over reactive and quaternary lists.</summary>
public class ReactiveViewFuzzTests
{
    /// <summary>The number of generated cases per property.</summary>
    private const int Iterations = 150;

    /// <summary>The number of generated cases per throttled property.</summary>
    private const int ThrottledIterations = 25;

    /// <summary>The coalescing window for throttled cases, in milliseconds.</summary>
    private const int ThrottleMilliseconds = 5;

    /// <summary>The longest generated mutation sequence.</summary>
    private const int MaxOps = 25;

    /// <summary>A view over a reactive list holds exactly the matching source items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ReactiveView_OverReactiveList_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new ReactiveList<int>();
                list.AddRange(initial);
                using var view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, TimeSpan.Zero, Sequencer.Immediate);

                foreach (var op in ops)
                {
                    ViewFuzzSupport.Apply(list, op);
                }

                list.Add(ViewFuzzSupport.Sentinel);
                await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Holds(view.Items, ViewFuzzSupport.Sentinel));

                var expected = ViewFuzzSupport.Sorted(list.Where(ViewFuzzSupport.Passes));
                await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            },
            iter: Iterations,
            threads: 1);

    /// <summary>A view over a quaternary list holds exactly the matching source items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ReactiveView_OverQuaternaryList_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new QuaternaryList<int>();
                list.AddRange(initial);
                using var view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, TimeSpan.Zero, Sequencer.Immediate);

                foreach (var op in ops)
                {
                    ViewFuzzSupport.Apply(list, op);
                }

                list.Add(ViewFuzzSupport.Sentinel);
                await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Holds(view.Items, ViewFuzzSupport.Sentinel));

                var expected = ViewFuzzSupport.Sorted(list.Where(ViewFuzzSupport.Passes));
                await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            },
            iter: Iterations,
            threads: 1);

    /// <summary>A throttled view on a background scheduler over a quaternary list converges to the filtered source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ReactiveView_OverQuaternaryList_Throttled_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new QuaternaryList<int>();
                list.AddRange(initial);
                using var view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default);

                foreach (var op in ops)
                {
                    ViewFuzzSupport.Apply(list, op);
                }

                list.Add(ViewFuzzSupport.Sentinel);
                await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Holds(view.Items, ViewFuzzSupport.Sentinel));

                var expected = ViewFuzzSupport.Sorted(list.Where(ViewFuzzSupport.Passes));
                await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            },
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>The public factory over a quaternary list yields a view that converges to the filtered source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PublicFactory_OverQuaternaryList_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new QuaternaryList<int>();
                list.AddRange(initial);
                using var view = ((IReactiveSource<int>)list).CreateView(ViewFuzzSupport.Passes, Sequencer.Immediate, 0);

                foreach (var op in ops)
                {
                    ViewFuzzSupport.Apply(list, op);
                }

                list.Add(ViewFuzzSupport.Sentinel);
                await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Holds(view.Items, ViewFuzzSupport.Sentinel));

                var expected = ViewFuzzSupport.Sorted(list.Where(ViewFuzzSupport.Passes));
                await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            },
            iter: Iterations,
            threads: 1);

    /// <summary>The public factory over a reactive list yields a view that converges to the filtered source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PublicFactory_OverReactiveListSource_Throttled_ConvergesToFilteredSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new ReactiveList<int>();
                list.AddRange(initial);
                using var view = ((IReactiveSource<int>)list).CreateView(ViewFuzzSupport.Passes, ReactiveListScheduler.Default, ThrottleMilliseconds);

                foreach (var op in ops)
                {
                    ViewFuzzSupport.Apply(list, op);
                }

                list.Add(ViewFuzzSupport.Sentinel);
                await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Holds(view.Items, ViewFuzzSupport.Sentinel));

                var expected = ViewFuzzSupport.Sorted(list.Where(ViewFuzzSupport.Passes));
                await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            },
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>A filtered view over a reactive list matches the source in source order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task FilteredReactiveView_OverReactiveList_ConvergesToFilteredSourceInOrder() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = new ReactiveList<int>();
                list.AddRange(initial);
                using var view = list.CreateView(ViewFuzzSupport.Passes, Sequencer.Immediate, 0);

                foreach (var op in ops)
                {
                    ViewFuzzSupport.Apply(list, op);
                }

                list.Add(ViewFuzzSupport.Sentinel);
                await ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Holds(view.Items, ViewFuzzSupport.Sentinel));

                var expected = list.Where(ViewFuzzSupport.Passes).ToArray();
                await Assert.That(ViewFuzzSupport.Copy(view.Items)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            },
            iter: Iterations,
            threads: 1);
}
