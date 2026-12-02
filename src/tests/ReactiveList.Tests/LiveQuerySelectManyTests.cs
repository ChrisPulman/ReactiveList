// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that SelectMany subscribes to an item's observable once when the item enters and unsubscribes exactly once when it leaves.</summary>
public class LiveQuerySelectManyTests
{
    /// <summary>The tag the filtered queries keep.</summary>
    private const int KeptTag = TestData.TestValueTwo;

    /// <summary>The tag of an item whose observable fails.</summary>
    private const int FailingTag = TestData.TestValueNine;

    /// <summary>The number of items that makes a rebuild replace the whole collection in one notification.</summary>
    private const int ResetItems = 40;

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

    /// <summary>Setting an item to the instance it already holds keeps its subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Replace_WithTheSameInstance_KeepsTheSubscription()
    {
        var row = new LiveQueryRow(0, 0, 0);
        using var list = new ReactiveList<LiveQueryRow>([row]);
        var counter = new LiveQuerySubscriptionCounter();
        using var subscription = list.Live.SelectMany(counter.Observe).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == 1);

        list[0] = row;

        // The sentinel is applied after the replacement, so once it is subscribed the replacement was handled.
        list.Add(new(1, 0, 0));
        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == TestData.TestValueTwo);
        await Assert.That(counter.Unsubscribed).IsEqualTo(0);
    }

    /// <summary>Replacing an item with an equal copy that is a different instance swaps the subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Replace_WithAnEqualCopy_SwapsTheSubscription()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        using var subscription = list.Live.SelectMany(counter.Observe).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == 1);

        list[0] = new(0, 0, 0);

        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == TestData.TestValueTwo && counter.Unsubscribed == 1);
        await Assert.That(counter.Active).IsEqualTo(1);
    }

    /// <summary>After one of two equal items is removed, an in-place change that takes the other out of the filter releases its subscription.</summary>
    /// <param name="removeFirst">Whether to remove the first of the two equal items, not the second.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RemoveOneOfTwoEqualItems_ThenChangeTheOther_ReleasesItsSubscription(bool removeFirst)
    {
        var first = new LiveQueryRow(0, 0, 0);
        using var list = new ReactiveList<LiveQueryRow>([first, first with { }]);
        var counter = new LiveQuerySubscriptionCounter();
        using var subscription = list.Live.Where(static r => r.Tag != KeptTag).SelectMany(counter.Observe).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueTwo);

        list.RemoveAt(removeFirst ? 0 : 1);
        var kept = list[0];
        kept.Change(KeptTag, 0);

        // Assigning an item to its own position is how a list reports that the item changed in place.
        list[0] = kept;

        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == 0);
        await Assert.That(counter.Unsubscribed).IsEqualTo(TestData.TestValueTwo);
    }

    /// <summary>An item whose observable fails synchronously while the query is rebuilt ends the merge and releases every subscription.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InnerError_DuringReset_ReleasesEverySubscription()
    {
        var rows = new LiveQueryRow[ResetItems];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new(i, 0, 0);
        }

        using var list = new ReactiveList<LiveQueryRow>(rows);
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();
        using var subscription = list.Live.SelectMany(r => r.Tag == FailingTag ? counter.ObserveFailing(r) : counter.Observe(r)).Subscribe(recorder);
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == ResetItems);

        var replacement = (LiveQueryRow[])rows.Clone();
        replacement[ResetItems / TestData.TestValueTwo] = new(ResetItems, FailingTag, 0);
        list.ReplaceAll(replacement);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Error is not null);
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == 0);
        await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
    }

    /// <summary>An item whose observable fails when it enters the query ends the merge and releases every subscription.</summary>
    /// <param name="sharded">Whether to use a sharded source.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InnerError_OnSubscribe_ReleasesEverySubscription(bool sharded)
    {
        using var source = CreateSource(sharded, [new(0, 0, 0), new(1, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();
        using var subscription = source.Live.SelectMany(r => r.Tag == FailingTag ? counter.ObserveFailing(r) : counter.Observe(r)).Subscribe(recorder);
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueTwo);

        Add(source, new(TestData.TestValueTwo, FailingTag, 0));

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Error is not null && counter.Active == 0);
        await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
    }

    /// <summary>An item whose observable fails later ends the merge and releases every subscription.</summary>
    /// <param name="sharded">Whether to use a sharded source.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InnerError_AfterSubscribe_ReleasesEverySubscription(bool sharded)
    {
        using var source = CreateSource(sharded, [new(0, 0, 0), new(1, 0, 0), new(TestData.TestValueTwo, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();
        using var subscription = source.Live.SelectMany(counter.ObserveControlled).Subscribe(recorder);
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueThree);

        counter.ControlFor(1).OnError(new InvalidOperationException("late failure"));

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Error is not null && counter.Active == 0);
        await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
    }

    /// <summary>An item's observable that completes does not end the merge, and its subscription is still released exactly once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InnerCompletion_KeepsTheMergeAndReleasesOnce()
    {
        LiveQueryRow[] rows = [new(0, 0, 0), new(1, 0, 0), new(TestData.TestValueTwo, 0, 0)];
        using var list = new ReactiveList<LiveQueryRow>(rows);
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();
        var subscription = list.Live.SelectMany(counter.ObserveCompleting).Subscribe(recorder);
        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == TestData.TestValueThree);

        list.RemoveAt(0);
        list.Add(new(TestData.TestValueThree, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => counter.Subscribed == TestData.TestValueFour);
        await Assert.That(recorder.Completed).IsFalse();
        await Assert.That(recorder.Error).IsNull();
        await Assert.That(counter.Unsubscribed).IsLessThanOrEqualTo(counter.Subscribed);

        subscription.Dispose();
        await Assert.That(counter.Subscribed).IsEqualTo(TestData.TestValueFour);
        await Assert.That(counter.Unsubscribed).IsEqualTo(TestData.TestValueFour);
    }

    /// <summary>Source writes made from an item's observable while it is subscribed are applied in order and keep the subscriptions balanced.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReentrantSourceWrites_KeepSubscriptionsBalanced()
    {
        const int LastId = 3;
        using var list = new ReactiveList<LiveQueryRow>();
        var counter = new LiveQuerySubscriptionCounter();
        var recorder = new LiveQueryRecorder<int>();
        var subscription = list.Live.SelectMany(r => counter.ObserveWith(r, row =>
        {
            if (row.Id < LastId)
            {
                list.Add(new(row.Id + 1, 0, 0));
            }
        })).Subscribe(recorder);

        list.Add(new(0, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == LastId + 1 && list.Count == LastId + 1);
        await Assert.That(recorder.Values.Order()).IsEquivalentTo([0, 1, TestData.TestValueTwo, LastId], CollectionOrdering.Matching);

        subscription.Dispose();
        await Assert.That(counter.Active).IsEqualTo(0);
    }

    /// <summary>Disposing the subscription from inside an item's observable releases that item and every other one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposeInsideACallback_ReleasesEverySubscription()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0), new(1, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        IDisposable? subscription = null;
        subscription = list.Live.SelectMany(r => counter.ObserveWith(r, row =>
        {
            if (row.Id == TestData.TestValueTwo)
            {
                subscription?.Dispose();
            }
        })).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueTwo);

        list.Add(new(TestData.TestValueTwo, 0, 0));
        list.Add(new(TestData.TestValueThree, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == 0);
        await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
    }

    /// <summary>Disposing on another thread while a drain is still subscribing an item releases every subscription once the drain ends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposeOnAnotherThread_DuringADrain_ReleasesEverySubscription()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0), new(1, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var subscription = list.Live.SelectMany(r => counter.ObserveWith(r, row =>
        {
            if (row.Id != TestData.TestValueTwo)
            {
                return;
            }

            entered.Set();

            // A bounded wait, so the drain finishes even when disposal waits for it.
            _ = release.Wait(TimeSpan.FromSeconds(TestData.TestValueTwo));
        })).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueTwo);

        var writer = Task.Run(() => list.AddRange([new(TestData.TestValueTwo, 0, 0), new(TestData.TestValueThree, 0, 0)]));
        await TestWaitHelpers.WaitUntilAsync(() => entered.IsSet);
        await Task.Run(subscription.Dispose);
        release.Set();
        await writer;

        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == 0);
        await Assert.That(counter.Subscribed).IsEqualTo(counter.Unsubscribed);
    }

    /// <summary>Once disposal returns, a drain that was subscribing on another thread has finished and every subscription is released.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_WhileADrainIsSubscribing_ReturnsOnlyWhenBalanced()
    {
        using var list = new QuaternaryList<LiveQueryRow>();
        list.AddRange([new(0, 0, 0), new(1, 0, 0)]);
        var counter = new LiveQuerySubscriptionCounter();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var subscription = list.Live.SelectMany(r => counter.ObserveWith(r, row =>
        {
            if (row.Id != TestData.TestValueTwo)
            {
                return;
            }

            entered.Set();

            // A bounded wait, so the drain finishes even if disposal never waits for it.
            _ = release.Wait(TimeSpan.FromSeconds(TestData.TestValueTwo));
        })).Subscribe(new LiveQueryRecorder<int>());
        await TestWaitHelpers.WaitUntilAsync(() => counter.Active == TestData.TestValueTwo);

        list.Add(new(TestData.TestValueTwo, 0, 0));
        await TestWaitHelpers.WaitUntilAsync(() => entered.IsSet);
        var balancedAtReturn = false;
        var disposal = Task.Run(() =>
        {
            subscription.Dispose();
            balancedAtReturn = counter.Subscribed == counter.Unsubscribed;
        });

        // Disposal waits for the drain, so it is still running until the drain is released. A short bounded wait covers the case where it does not.
        _ = SpinWait.SpinUntil(() => disposal.IsCompleted, TimeSpan.FromMilliseconds(TestData.TestValueTen * TestData.TestValueTen));
        release.Set();
        await disposal;

        await Assert.That(balancedAtReturn).IsTrue();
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

    /// <summary>Creates a source holding items.</summary>
    /// <param name="sharded">Whether to create a sharded list.</param>
    /// <param name="rows">The items.</param>
    /// <returns>The source.</returns>
    private static IReactiveSource<LiveQueryRow> CreateSource(bool sharded, LiveQueryRow[] rows)
    {
        if (!sharded)
        {
            return new ReactiveList<LiveQueryRow>(rows);
        }

        var list = new QuaternaryList<LiveQueryRow>();
        list.AddRange(rows);
        return list;
    }

    /// <summary>Adds an item to a source made by <see cref="CreateSource(bool, LiveQueryRow[])"/>.</summary>
    /// <param name="source">The source.</param>
    /// <param name="row">The item.</param>
    private static void Add(IReactiveSource<LiveQueryRow> source, LiveQueryRow row)
    {
        if (source is QuaternaryList<LiveQueryRow> quaternary)
        {
            quaternary.Add(row);
            return;
        }

        ((ReactiveList<LiveQueryRow>)source).Add(row);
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
