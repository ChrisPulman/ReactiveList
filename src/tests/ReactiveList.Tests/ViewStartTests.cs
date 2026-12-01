// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a view does not lose changes made, or drains requested, before it starts observing.</summary>
public sealed class ViewStartTests
{
    /// <summary>The value added between the initial copy and the subscription.</summary>
    private const int InTheGap = 9;

    /// <summary>The items the source holds when a view is built.</summary>
    private static readonly int[] Existing = [1, 2];

    /// <summary>The items expected once the value in the gap is included.</summary>
    private static readonly int[] WithGap = [1, 2, InTheGap];

    /// <summary>The engines checked.</summary>
    public enum EngineKind
    {
        /// <summary>A filtered engine.</summary>
        Filtered = 0,

        /// <summary>A sorted engine.</summary>
        Sorted = 1,

        /// <summary>A grouped engine.</summary>
        Grouped = 2,
    }

    /// <summary>A change that lands after a non-versioned source was copied and before the view subscribed is not lost.</summary>
    /// <param name="kind">The engine kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EngineKind.Filtered)]
    [Arguments(EngineKind.Sorted)]
    [Arguments(EngineKind.Grouped)]
    public async Task Start_NonVersionedSourceChangedAfterCopy_IncludesTheChange(EngineKind kind)
    {
        using var inner = new QuaternaryList<int>();
        inner.AddRange(Existing);
        using var source = new LiveQueryCountingSource<int>(inner);

        int[] items;
        switch (kind)
        {
            case EngineKind.Filtered:
            {
                using var engine = new FilteredViewEngine<int>(source, static _ => true);
                inner.Add(InTheGap);
                engine.Start(TimeSpan.Zero, Sequencer.Immediate);
                items = ViewFuzzSupport.Sorted(engine.Filtered);
                break;
            }

            case EngineKind.Sorted:
            {
                using var engine = new SortedViewEngine<int>(source, Comparer<int>.Default);
                inner.Add(InTheGap);
                engine.Start(TimeSpan.Zero, Sequencer.Immediate);
                items = ViewFuzzSupport.Sorted(engine.Sorted);
                break;
            }

            default:
            {
                using var engine = new GroupedViewEngine<int, int>(source, static value => value);
                inner.Add(InTheGap);
                engine.Start(TimeSpan.Zero, Sequencer.Immediate);
                items = ViewFuzzSupport.Sorted(engine.SnapshotKeys());
                break;
            }
        }

        await Assert.That(items).IsEquivalentTo(WithGap, CollectionOrdering.Matching);
    }

    /// <summary>A filter queued before the view started is applied by the first drain.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Start_FilterQueuedBeforeStart_IsApplied()
    {
        using var inner = new QuaternaryList<int>();
        inner.AddRange(Existing);
        using var engine = new FilteredViewEngine<int>(inner, static _ => true);
        var sequencer = new ControllableSequencer();

        engine.SetFilter(static value => value == 1);
        engine.Start(TimeSpan.Zero, sequencer);
        sequencer.RunAll();

        await Assert.That(engine.Filtered.Count).IsEqualTo(1);
    }
}
