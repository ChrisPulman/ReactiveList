// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks how <see cref="ViewDispatcher"/> and <see cref="DisposalGate"/> behave around disposal.</summary>
public class ViewDispatcherLifecycleTests
{
    /// <summary>An immediate dispatcher with no throttle drains on the calling thread.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Notify_ImmediateWithoutThrottle_DrainsAtOnce()
    {
        StrongBox<int> drains = new();
        ViewDispatcher dispatcher = new(ReactiveListScheduler.Immediate, TimeSpan.Zero, () => drains.Value++);

        dispatcher.Notify();

        await Assert.That(drains.Value).IsEqualTo(1);
    }

    /// <summary>A disposed dispatcher drains nothing, whether the window elapses or a scheduled run starts.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Disposed_WindowElapsedAndRun_DrainNothing()
    {
        StrongBox<int> drains = new();
        ViewDispatcher dispatcher = new(ReactiveListScheduler.Immediate, TimeSpan.Zero, () => drains.Value++);
        dispatcher.Dispose();

        dispatcher.OnWindowElapsed();
        dispatcher.Run();
        dispatcher.Notify();

        await Assert.That(drains.Value).IsEqualTo(0);
    }

    /// <summary>A closed gate reports it, and entering a closed gate fails.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposalGate_Close_ReportsClosedAndRefusesEntry()
    {
        DisposalGate gate = new();
        var openEntered = gate.TryEnter();
        gate.Exit();

        gate.Close();

        await Assert.That(openEntered).IsTrue();
        await Assert.That(gate.IsClosed).IsTrue();
        await Assert.That(gate.TryEnter()).IsFalse();
    }
}
