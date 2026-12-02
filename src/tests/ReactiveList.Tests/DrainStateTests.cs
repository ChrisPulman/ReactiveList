// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the hand-off between the delivering thread and publishers in <see cref="DrainState"/>.</summary>
public class DrainStateTests
{
    /// <summary>The state with one change queued behind the delivering thread.</summary>
    private const int OneQueued = DrainState.DrainingBit + DrainState.QueuedStep;

    /// <summary>The state with two changes queued behind the delivering thread.</summary>
    private const int TwoQueued = OneQueued + DrainState.QueuedStep;

    /// <summary>An item value placed in the queue.</summary>
    private const int Item = 7;

    /// <summary>A queued item is counted and enqueued when the state did not move.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueueBehind_StateUnchanged_CountsAndEnqueues()
    {
        var state = DrainState.DrainingBit;
        Queue<int>? pending = null;
        var item = Item;

        var owner = DrainState.QueueBehind(ref state, ref pending, in item, DrainState.DrainingBit);

        await Assert.That(owner).IsFalse();
        await Assert.That(state).IsEqualTo(OneQueued);
        await Assert.That(pending!.Dequeue()).IsEqualTo(Item);
    }

    /// <summary>The caller becomes the delivering thread when ownership was released after the state was read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueueBehind_OwnershipReleased_BecomesOwner()
    {
        var state = 0;
        Queue<int>? pending = null;
        var item = Item;

        var owner = DrainState.QueueBehind(ref state, ref pending, in item, DrainState.DrainingBit);

        await Assert.That(owner).IsTrue();
        await Assert.That(state).IsEqualTo(DrainState.DrainingBit);
        await Assert.That(pending).IsNull();
    }

    /// <summary>The queue count is raised from the state that was seen when the state moved on after it was read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueueBehind_StateMovedOn_RetriesFromTheSeenState()
    {
        var state = OneQueued;
        Queue<int>? pending = null;
        var item = Item;

        var owner = DrainState.QueueBehind(ref state, ref pending, in item, DrainState.DrainingBit);

        await Assert.That(owner).IsFalse();
        await Assert.That(state).IsEqualTo(TwoQueued);
        await Assert.That(pending!.Count).IsEqualTo(1);
    }

    /// <summary>A queued item is handed to the delivering thread and the queue count goes down.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TakeNext_QueuedItem_DequeuesAndLowersTheCount()
    {
        var state = OneQueued;
        Queue<int>? pending = new();
        pending.Enqueue(Item);

        var taken = DrainState.TakeNext(ref state, ref pending, new(), out var next);

        await Assert.That(taken).IsTrue();
        await Assert.That(next).IsEqualTo(Item);
        await Assert.That(state).IsEqualTo(DrainState.DrainingBit);
    }

    /// <summary>Ownership is released when nothing was queued.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TakeNext_NothingQueued_ReleasesOwnership()
    {
        var state = DrainState.DrainingBit;
        Queue<int>? pending = null;

        var taken = DrainState.TakeNext(ref state, ref pending, new(), out var next);

        await Assert.That(taken).IsFalse();
        await Assert.That(next).IsEqualTo(0);
        await Assert.That(state).IsEqualTo(0);
    }
}
