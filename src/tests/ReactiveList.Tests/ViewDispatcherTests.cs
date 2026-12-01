// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies the coalescing dispatcher never loses a wake-up when scheduling races with a drain.</summary>
public sealed class ViewDispatcherTests
{
    /// <summary>The drains expected from two notifications that race.</summary>
    private const int TwoDrains = 2;

    /// <summary>A drain that ran before its schedule handle was recorded must not cancel the drain scheduled after it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Notify_DrainRunsBeforeHandleIsTracked_LaterDrainStillRuns()
    {
        var sequencer = new ControllableSequencer();
        var drains = 0;
        var dispatcher = new ViewDispatcher(sequencer, TimeSpan.Zero, () => drains++);

        // The first request runs inline, then a second producer notifies before the first producer records its handle.
        sequencer.RunInline = static ordinal => ordinal == 1;
        sequencer.Accepted = ordinal =>
        {
            if (ordinal == 1)
            {
                dispatcher.Notify();
            }
        };

        dispatcher.Notify();
        sequencer.RunAll();

        await Assert.That(drains).IsEqualTo(TwoDrains);

        // The dispatcher must still accept work afterwards.
        sequencer.RunInline = null;
        sequencer.Accepted = null;
        dispatcher.Notify();
        sequencer.RunAll();

        await Assert.That(drains).IsEqualTo(TwoDrains + 1);
    }

    /// <summary>Disposing cancels a drain that has not run.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_PendingDrain_DoesNotRun()
    {
        var sequencer = new ControllableSequencer();
        var drains = 0;
        var dispatcher = new ViewDispatcher(sequencer, TimeSpan.Zero, () => drains++);

        dispatcher.Notify();
        dispatcher.Dispose();
        sequencer.RunAll();

        await Assert.That(drains).IsEqualTo(0);
    }
}
