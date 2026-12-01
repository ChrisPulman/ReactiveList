// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies common source notifications reach a view incrementally instead of through a full source copy.</summary>
public class ViewIncrementalApplyTests
{
    /// <summary>The value inserted at the head of a list.</summary>
    private const int InsertedValue = 5;

    /// <summary>The value written over an existing entry.</summary>
    private const int ReplacementValue = 7;

    /// <summary>The index an entry is moved to, and the length of a removed range.</summary>
    private const int Span = 2;

    /// <summary>The number of concurrent writers.</summary>
    private const int WriterCount = 4;

    /// <summary>The gap between the first values of two writers.</summary>
    private const int WriterStride = 10_000;

    /// <summary>The number of writes each writer makes.</summary>
    private const int WritesPerWriter = 500;

    /// <summary>The items a list starts with.</summary>
    private static readonly int[] Initial = [1, 2, 3];

    /// <summary>The values added in one batch.</summary>
    private static readonly int[] Batch = [1, 2, 3, 4, 5, 7, 8];

    /// <summary>The values removed as a batch.</summary>
    private static readonly int[] RemovedBatch = [2, 4];

    /// <summary>Single and batch notifications on a reactive list never trigger a resync.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReactiveList_CommonNotifications_ApplyWithoutResync()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(Initial);
        using var view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, TimeSpan.Zero, Sequencer.Immediate);
        await SettleAsync(view, list);
        var baseline = view.ResyncCount;

        list.Add(ViewFuzzSupport.Sentinel);
        await SettleAsync(view, list);
        list.Add(1);
        await SettleAsync(view, list);
        list.Insert(0, InsertedValue);
        await SettleAsync(view, list);
        list.AddRange(Batch);
        await SettleAsync(view, list);
        list[1] = ReplacementValue;
        await SettleAsync(view, list);
        list.Move(0, Span);
        await SettleAsync(view, list);
        _ = list.Remove(Batch[0]);
        await SettleAsync(view, list);
        list.RemoveAt(0);
        await SettleAsync(view, list);
        list.RemoveRange(0, Span);
        await SettleAsync(view, list);
        list.Remove((IEnumerable<int>)RemovedBatch);
        await SettleAsync(view, list);
        list.Clear();
        await SettleAsync(view, list);

        await Assert.That(view.ResyncCount).IsEqualTo(baseline);
    }

    /// <summary>Single and batch notifications on a quaternary list never trigger a resync.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_CommonNotifications_ApplyWithoutResync()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Initial);
        using var view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, TimeSpan.Zero, Sequencer.Immediate);

        // A versioned source needs no confirming copy, so the copy taken at creation is the only one.
        var baseline = view.ResyncCount;
        list.Add(ViewFuzzSupport.Sentinel);
        await SettleAsync(view, list);

        list.Add(1);
        await SettleAsync(view, list);
        list.AddRange(Batch);
        await SettleAsync(view, list);
        _ = list.Remove(Batch[0]);
        await SettleAsync(view, list);
        list.RemoveRange(RemovedBatch);
        await SettleAsync(view, list);
        list.Clear();
        await SettleAsync(view, list);

        await Assert.That(view.ResyncCount).IsEqualTo(baseline);
    }

    /// <summary>A view over a quaternary list converges under concurrent writers without taking a confirming copy.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_ConcurrentWriters_ConvergeWithoutConfirmingCopy()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Initial);
        using var view = new ReactiveView<int>(list, ViewFuzzSupport.Passes, TimeSpan.Zero, Sequencer.Immediate);
        var baseline = view.ResyncCount;

        var writers = new Task[WriterCount];
        for (var w = 0; w < WriterCount; w++)
        {
            var start = (w + 1) * WriterStride;
            writers[w] = Task.Run(() => WriteRange(list, start));
        }

        await Task.WhenAll(writers);
        await SettleAsync(view, list);

        await Assert.That(view.ResyncCount).IsEqualTo(baseline);
    }

    /// <summary>Adds and removes a run of values one at a time.</summary>
    /// <param name="list">The list to write to.</param>
    /// <param name="start">The first value.</param>
    private static void WriteRange(QuaternaryList<int> list, int start)
    {
        for (var i = 0; i < WritesPerWriter; i++)
        {
            list.Add(start + i);
            if ((i & 1) == 1)
            {
                _ = list.Remove(start + i - 1);
            }
        }
    }

    /// <summary>Waits until the view matches the filtered source ignoring order.</summary>
    /// <param name="view">The view.</param>
    /// <param name="source">The source.</param>
    /// <returns>A task that completes when the view has converged.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task SettleAsync(ReactiveView<int> view, IReactiveSource<int> source) =>
        ViewFuzzSupport.SettleAsync(() => ViewFuzzSupport.Sorted(view.Items).SequenceEqual(ViewFuzzSupport.Sorted(source.ToArray().Where(ViewFuzzSupport.Passes))));
}
