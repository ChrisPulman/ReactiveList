// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the replay and lifetime of collection-wide notification deferrals.</summary>
public class NotificationDeferralTests
{
    /// <summary>Copied and nested tokens release one reset even when disposed out of order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_NestedAndCopiedTokens_PublishOneReset()
    {
        const int retained = TestData.TestValueTwo;
        const int replacement = TestData.TestValueThree;
        using ReactiveList<int> source = [1, retained];
        using var view = new ReactiveView<int>(source.Stream, source.ToArray(), static _ => true, TimeSpan.Zero, Sequencer.Immediate);
        var mirror = source.Items;
        var stream = new LiveQueryRecorder<CacheNotify<int>>();
        using var subscription = source.Stream.Subscribe(stream);
        var actions = new List<NotifyCollectionChangedAction>();
        source.CollectionChanged += (_, args) => actions.Add(args.Action);
        var first = source.DeferNotifications();
        var copy = first;
        var last = source.DeferNotifications();

        source.RemoveAt(0);
        source.Insert(0, replacement);
        first.Dispose();
        copy.Dispose();

        await Assert.That(source.ToArray()).IsEquivalentTo([replacement, retained], CollectionOrdering.Matching);
        await Assert.That(mirror.ToArray()).IsEquivalentTo([1, retained], CollectionOrdering.Matching);
        await Assert.That(stream.Values).IsEmpty();
        await Assert.That(actions).IsEmpty();

        last.Dispose();

        var reset = stream.Values.Single();
        await Assert.That(reset.Action).IsEqualTo(CacheAction.Reset);
        await Assert.That(reset.Batch!.Items).IsEquivalentTo([replacement, retained], CollectionOrdering.Matching);
        await Assert.That(mirror.ToArray()).IsEquivalentTo([replacement, retained], CollectionOrdering.Matching);
        await Assert.That(view.Items.ToArray()).IsEquivalentTo([replacement, retained], CollectionOrdering.Matching);
        await Assert.That(actions).IsEquivalentTo([NotifyCollectionChangedAction.Reset]);
        await Assert.That(source.ItemsAdded.ToArray()).IsEquivalentTo([replacement]);
        await Assert.That(source.ItemsRemoved.ToArray()).IsEquivalentTo([1]);
    }

    /// <summary>An empty reset is retained by filtered views and maps to a clear change.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_ClearDuringDeferral_UpdatesFilteredAndChangeSetObservers()
    {
        using ReactiveList<int> source = [TestData.TestValueTwo];
        using var view = new ReactiveView<int>(source.Stream, source.ToArray(), static value => (value & 1) == 0, TimeSpan.Zero, Sequencer.Immediate);
        var changes = new LiveQueryRecorder<ChangeSet<int>>();
        using var subscription = source.Stream.ToChangeSets().Subscribe(changes);
        using (source.DeferNotifications())
        {
            source.Clear();
        }

        var reset = changes.Values.Single();
        await Assert.That(reset.Count).IsEqualTo(1);
        await Assert.That(reset[0].Reason).IsEqualTo(ChangeReason.Clear);
        await Assert.That(view.Items.ToArray()).IsEmpty();
    }

    /// <summary>Starting and releasing a scope without changing the list emits nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_EmptyScopeAndDefaultToken_PublishNothing()
    {
        using ReactiveList<int> source = [1, TestData.TestValueTwo];
        var recorder = new LiveQueryRecorder<CacheNotify<int>>();
        using var subscription = source.Stream.Subscribe(recorder);
        var scope = source.DeferNotifications();
        scope.Dispose();
        default(NotificationDeferral).Dispose();

        await Assert.That(recorder.Values).IsEmpty();
    }

    /// <summary>Disposal cancels the pending reset without losing stream completion.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_DisposeWithOpenDeferral_CompletesWithoutReset()
    {
        ReactiveList<int> source = [];
        var recorder = new LiveQueryRecorder<CacheNotify<int>>();
        using var subscription = source.Stream.Subscribe(recorder);
        var scope = source.DeferNotifications();
        source.Add(1);
        source.Dispose();
        scope.Dispose();

        await Assert.That(recorder.Completed).IsTrue();
        await Assert.That(recorder.Values).IsEmpty();
    }

    /// <summary>Concurrent shard writes publish one reset followed by ordinary notifications.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ShardedList_ConcurrentNestedScopes_PublishOneOrderedReset()
    {
        const int writeCount = 32;
        using QuaternaryList<int> source = [];
        var recorder = new LiveQueryRecorder<VersionedNotification<int>>();
        using var subscription = source.VersionedStream.Subscribe(recorder);
        using (source.DeferNotifications())
        {
            await Parallel.ForAsync(0, writeCount, (item, _) =>
            {
                using var inner = source.DeferNotifications();
                source.Add(item);
                return ValueTask.CompletedTask;
            });

            await Assert.That(source.Count).IsEqualTo(writeCount);
            await Assert.That(recorder.Values).IsEmpty();
        }

        source.Add(writeCount);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Values.Length > 1);
        var notifications = recorder.Values;
        await Assert.That(notifications.Select(static value => value.Notification.Action).ToArray())
            .IsEquivalentTo([CacheAction.Reset, CacheAction.Added], CollectionOrdering.Matching);
        await Assert.That(notifications[0].Notification.Batch!.Items).IsEquivalentTo(Enumerable.Range(0, writeCount).ToArray());
        await Assert.That(notifications[1].Version).IsGreaterThan(notifications[0].Version);
    }

    /// <summary>A dictionary reset covers upsert and removal while keeping its live query and property events consistent.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ShardedDictionary_MixedWrites_ResetsLiveQueryAndNotifiesPropertiesOnce()
    {
        const int keyToRemove = 2;
        const int keyToAdd = 3;
        const int initialValue = 10;
        const int updatedValue = 100;
        using QuaternaryDictionary<int, int> source = [];
        source.Add(1, initialValue);
        source.Add(keyToRemove, initialValue);
        var messages = new LiveQueryRecorder<CacheNotify<KeyValuePair<int, int>>>();
        var values = new LiveQueryRecorder<LiveValue<int>>();
        using var subscription = source.Stream.Subscribe(messages);
        using var observer = source.Live.ObserveValue(1).Subscribe(values);
        var properties = new List<string>();
        source.PropertyChanged += (_, args) => properties.Add(args.PropertyName ?? string.Empty);

        using (source.DeferNotifications())
        {
            source.AddOrUpdate(1, updatedValue);
            source.RemoveKeys([keyToRemove]);
            source.Add(keyToAdd, initialValue);
            await Assert.That(properties).IsEmpty();
            await Assert.That(values.Last.Value).IsEqualTo(initialValue);
        }

        await TestWaitHelpers.WaitUntilAsync(() => messages.Values.Length != 0 && values.Last.Value == updatedValue);
        var reset = messages.Values.Single();
        await Assert.That(reset.Action).IsEqualTo(CacheAction.Reset);
        await Assert.That(reset.Batch!.Items).IsEquivalentTo(source.ToArray());
        await Assert.That(properties).IsEquivalentTo(["Count", "Item[]"], CollectionOrdering.Matching);
    }
}
