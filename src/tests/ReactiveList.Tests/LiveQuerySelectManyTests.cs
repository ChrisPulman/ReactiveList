// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that SelectMany subscribes to an item's observable once when the item enters and unsubscribes exactly once when it leaves.</summary>
public class LiveQuerySelectManyTests
{
    /// <summary>The tag the filtered queries keep.</summary>
    private const int KeptTag = TestData.TestValueTwo;

    /// <summary>Subscriptions balance the included items after any mutation sequence on an ordered list, and reach zero on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_SubscriptionsBalanceAfterAnyMutations()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            using var list = new ReactiveList<LiveQueryRow>();
            var nextId = 0;
            var counter = new LiveQuerySubscriptionCounter();
            var all = new LiveQuerySubscriptionCounter();
            var recorder = new LiveQueryRecorder<int>();
            var subscription = list.Live.Where(static r => r.Tag != KeptTag).SelectMany(counter.Observe).Subscribe(recorder);
            var allSubscription = list.Live.SelectMany(all.Observe).Subscribe(new LiveQueryRecorder<int>());
            foreach (var op in script)
            {
                LiveQueryOps.Apply(list, op, ref nextId);
            }

            await TestWaitHelpers.WaitUntilAsync(() => counter.Active == list.Count(static r => r.Tag != KeptTag) && all.Active == list.Count);

            subscription.Dispose();
            subscription.Dispose();
            allSubscription.Dispose();
            await Assert.That(counter.Active).IsEqualTo(0);
            await Assert.That(all.Active).IsEqualTo(0);
            await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
        }
    }

    /// <summary>Subscriptions balance the included items after any mutation sequence on a sharded list, and reach zero on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_SubscriptionsBalanceAfterAnyMutations()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            using var list = new QuaternaryList<LiveQueryRow>();
            var nextId = 0;
            var counter = new LiveQuerySubscriptionCounter();
            var subscription = list.Live.Where(static r => r.Tag != KeptTag).SelectMany(counter.Observe).Subscribe(new LiveQueryRecorder<int>());
            foreach (var op in script)
            {
                LiveQueryOps.Apply(list, op, ref nextId);
            }

            await TestWaitHelpers.WaitUntilAsync(() => counter.Active == list.ToArray().Count(static r => r.Tag != KeptTag));

            subscription.Dispose();
            await Assert.That(counter.Active).IsEqualTo(0);
            await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
        }
    }

    /// <summary>Subscriptions balance when the source is disposed while items are still included.</summary>
    /// <param name="sharded">Whether to exercise the versioned sharded source.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SourceDisposed_ReleasesEveryItemSubscription(bool sharded)
    {
        LiveQueryRow[] rows = [new(0, 0, 0), new(1, 0, 0), new(TestData.TestValueTwo, 0, 0)];
        IReactiveSource<LiveQueryRow> list = sharded ? new QuaternaryList<LiveQueryRow>() : new ReactiveList<LiveQueryRow>(rows);
        if (list is QuaternaryList<LiveQueryRow> quaternary)
        {
            quaternary.AddRange(rows);
        }

        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();
        using var subscription = list.Live.SelectMany(counter.Observe).Subscribe(recorder);
        using (list)
        {
            await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueThree);
        }

        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == 0 && recorder.Completed);
        await Assert.That(counter.Subscribed).IsEqualTo(TestData.TestValueThree);
    }

    /// <summary>Replacing an item with an equal one keeps its subscription, and replacing it with a different one swaps it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Replace_SwapsOnlyWhenTheItemDiffers()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        using var subscription = list.Live.SelectMany(counter.Observe).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == 1);

        list[0] = new(0, 0, 0);
        await Assert.That(list[0].Id).IsEqualTo(0);
        list[0] = new(1, 0, 0);

        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == counter.Unsubscribed + 1 && counter.Subscribed >= TestData.TestValueTwo);
        await Assert.That(counter.Active).IsEqualTo(1);
    }

    /// <summary>The result selector form combines each value with its item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResultSelector_CombinesValuesWithItems()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(TestData.TestValueFive, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();

        using var subscription = list.Live.SelectMany(counter.Observe, static (row, id) => row.Id + id).Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Values.SequenceEqual([TestData.TestValueTen]));
    }

    /// <summary>A removed item and a disposed subscription do not keep items or the source alive.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemovedItems_AreNotRetainedByTheSubscription()
    {
        using var list = new ReactiveList<LiveQueryHeavy>();
        var references = Populate(list);
        using var subscription = list.Live.SelectMany(static h => new Signal<int>()).Subscribe(new LiveQueryRecorder<int>());

        list.Clear();

        // A new mutation replaces the source list's own removal history.
        list.Add(new(0));

        await TestWaitHelpers.WaitUntilAsync(() => AllCollected(references));
    }

    /// <summary>A disposed subscription does not keep the source alive.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposedSubscription_DoesNotRetainTheSource()
    {
        var reference = CreateAndDispose();

        await TestWaitHelpers.WaitUntilAsync(() => !CollectAndCheck(reference));
    }

    /// <summary>Creates items held only by a list and returns weak references to them.</summary>
    /// <param name="list">The list to fill.</param>
    /// <returns>Weak references to the items.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Populate(ReactiveList<LiveQueryHeavy> list)
    {
        var references = new WeakReference[TestData.TestValueFive];
        for (var i = 0; i < references.Length; i++)
        {
            var item = new LiveQueryHeavy(i);
            references[i] = new(item);
            list.Add(item);
        }

        return references;
    }

    /// <summary>Subscribes to a list, disposes the subscription and returns a weak reference to the list.</summary>
    /// <returns>A weak reference to the list.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateAndDispose()
    {
        var list = new ReactiveList<LiveQueryHeavy>([new(0)]);
        var subscription = list.Live.SelectMany(static h => new Signal<int>()).Subscribe(new LiveQueryRecorder<int>());
        subscription.Dispose();
        return new(list);
    }

    /// <summary>Collects garbage and tells whether every referenced item is gone.</summary>
    /// <param name="references">The weak references.</param>
    /// <returns><see langword="true"/> when all items were collected.</returns>
    private static bool AllCollected(WeakReference[] references)
    {
        _ = GC.GetTotalMemory(forceFullCollection: true);
        return Array.TrueForAll(references, static r => !r.IsAlive);
    }

    /// <summary>Collects garbage and tells whether the referenced object is still alive.</summary>
    /// <param name="reference">The weak reference.</param>
    /// <returns><see langword="true"/> when the object is still alive.</returns>
    private static bool CollectAndCheck(WeakReference reference)
    {
        _ = GC.GetTotalMemory(forceFullCollection: true);
        return reference.IsAlive;
    }
}
