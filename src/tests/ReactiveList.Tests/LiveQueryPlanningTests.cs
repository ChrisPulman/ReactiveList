// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that a terminal plans a recorded query onto exactly one subscription to the source stream.</summary>
public class LiveQueryPlanningTests
{
    /// <summary>The number of items given to each source.</summary>
    private const int ItemCount = TestData.TestValueFive;

    /// <summary>The terminals, each starting a query and returning what disposes it.</summary>
    private static readonly IReadOnlyList<KeyValuePair<string, Func<IReactiveSource<LiveQueryRow>, IDisposable>>> Plans =
    [
        new("where view", static s => s.Live.Where(static r => r.Tag != 0).ToView(Sequencer.Immediate, 0)),
        new("orderBy view", static s => s.Live.OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0)),
        new("where orderBy view", static s => s.Live.Where(static r => r.Tag != 0).OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0)),
        new("skip take view", static s => s.Live.Skip(1).Take(ItemCount).ToView(Sequencer.Immediate, 0)),
        new("orderBy skip take view", static s => s.Live.OrderBy(static r => r.Rank).Skip(1).Take(ItemCount).ToView(Sequencer.Immediate, 0)),
        new("select view", static s => s.Live.Select(static r => r.Id).ToView(Sequencer.Immediate, 0)),
        new("select orderBy view", static s => s.Live.Select(static r => r.Id).OrderByDescending(static id => id).ToView(Sequencer.Immediate, 0)),
        new(
            "where orderBy skip take select view",
            static s => s.Live.Where(static r => r.Tag != 0).OrderBy(static r => r.Rank).Skip(1).Take(ItemCount).Select(static r => r.Id).ToView(Sequencer.Immediate, 0)),
        new("orderBy select view", static s => s.Live.OrderBy(static r => r.Rank).Select(static r => r.Id).ToView(Sequencer.Immediate, 0)),
        new("orderBy select group view", static s => s.Live.OrderBy(static r => r.Rank).Select(static r => r.Id).GroupBy(static id => id % TestData.TestValueTwo).ToView(Sequencer.Immediate, 0)),
        new("orderBy select count", static s => s.Live.OrderBy(static r => r.Rank).Select(static r => r.Id).Where(static id => id > 0).Count().Subscribe(new LiveQueryRecorder<int>())),
        new("group element view", static s => s.Live.GroupBy(static r => r.Tag, static r => r.Id).ToView(Sequencer.Immediate, 0)),
        new("group view", static s => s.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0)),
        new("where orderBy group view", static s => s.Live.Where(static r => r.Tag != 0).OrderBy(static r => r.Rank).GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0)),
        new("count", static s => s.Live.Count().Subscribe(new LiveQueryRecorder<int>())),
        new("count where", static s => s.Live.Where(static r => r.Tag != 0).Count().Subscribe(new LiveQueryRecorder<int>())),
        new("any", static s => s.Live.Any().Subscribe(new LiveQueryRecorder<bool>())),
        new("contains", static s => s.Live.Contains(new(0, 0, 0)).Subscribe(new LiveQueryRecorder<bool>())),
        new("selectMany", static s => s.Live.SelectMany(static r => new Signal<int>()).Subscribe(new LiveQueryRecorder<int>())),
        new("where selectMany", static s => s.Live.Where(static r => r.Tag != 0).SelectMany(static r => new Signal<int>()).Subscribe(new LiveQueryRecorder<int>())),
    ];

    /// <summary>Every terminal over an ordered list subscribes to its stream exactly once and releases it on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_EveryTerminalSubscribesOnce()
    {
        foreach (var plan in Plans)
        {
            using var inner = new ReactiveList<LiveQueryRow>();
            var source = new LiveQueryCountingList<LiveQueryRow>(inner);
            var terminal = plan.Value(source);

            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);
            Populate(inner);
            await Task.Yield();
            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);

            terminal.Dispose();
            await Assert.That(source.ActiveSubscriptions).IsEqualTo(0).Because(plan.Key);
        }
    }

    /// <summary>Every terminal over an ordered list that publishes versioned snapshots subscribes to its stream exactly once and releases it on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedOrderedList_EveryTerminalSubscribesOnce()
    {
        foreach (var plan in Plans)
        {
            using var inner = new ReactiveList<LiveQueryRow>();
            var source = new LiveQueryVersionedList<LiveQueryRow>(inner);
            var terminal = plan.Value(source);

            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);
            Populate(inner);
            await Task.Yield();
            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);

            terminal.Dispose();
            await Assert.That(source.ActiveSubscriptions).IsEqualTo(0).Because(plan.Key);
        }
    }

    /// <summary>Every terminal over an unordered source subscribes to its stream exactly once and releases it on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnorderedSource_EveryTerminalSubscribesOnce()
    {
        foreach (var plan in Plans)
        {
            using var inner = new QuaternaryList<LiveQueryRow>();
            var source = new LiveQueryCountingSource<LiveQueryRow>(inner);
            var terminal = plan.Value(source);

            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);
            Populate(inner);
            await Task.Yield();
            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);

            terminal.Dispose();
            await Assert.That(source.ActiveSubscriptions).IsEqualTo(0).Because(plan.Key);
        }
    }

    /// <summary>Every terminal over the versioned sharded list subscribes to a stream exactly once and releases it on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedSource_EveryTerminalSubscribesOnce()
    {
        foreach (var plan in Plans)
        {
            using var inner = new QuaternaryList<LiveQueryRow>();
            var source = new LiveQueryVersionedSource<LiveQueryRow>(inner);
            var terminal = plan.Value(source);

            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);
            Populate(inner);
            await Task.Yield();
            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);

            terminal.Dispose();
            await Assert.That(source.ActiveSubscriptions).IsEqualTo(0).Because(plan.Key);
        }
    }

    /// <summary>Every dictionary terminal over the versioned sharded dictionary subscribes to a stream exactly once and releases it on dispose.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionedDictionary_EveryTerminalSubscribesOnce()
    {
        IReadOnlyList<KeyValuePair<string, Func<IReactiveSource<KeyValuePair<int, LiveQueryRow>>, IDisposable>>> plans =
        [
            new("where view", static s => s.Live.Where(static kv => kv.Value.Tag != 0).ToView(Sequencer.Immediate, 0)),
            new("orderBy skip take select view", static s => s.Live.OrderBy(static kv => kv.Value.Rank).Skip(1).Take(ItemCount).Select(static kv => kv.Key).ToView(Sequencer.Immediate, 0)),
            new("group view", static s => s.Live.GroupBy(static kv => kv.Value.Tag).ToView(Sequencer.Immediate, 0)),
            new("count", static s => s.Live.Where(static kv => kv.Value.Tag != 0).Count().Subscribe(new LiveQueryRecorder<int>())),
            new("selectMany", static s => s.Live.SelectMany(static kv => new Signal<int>()).Subscribe(new LiveQueryRecorder<int>())),
        ];
        foreach (var plan in plans)
        {
            using var inner = new QuaternaryDictionary<int, LiveQueryRow>();
            var source = new LiveQueryVersionedSource<KeyValuePair<int, LiveQueryRow>>(inner);
            var terminal = plan.Value(source);

            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);
            for (var i = 0; i < ItemCount; i++)
            {
                inner.AddOrUpdate(i, new(i, i % TestData.TestValueTwo, i % TestData.TestValueThree));
            }

            await Task.Yield();
            await Assert.That(source.Subscriptions).IsEqualTo(1).Because(plan.Key);

            terminal.Dispose();
            await Assert.That(source.ActiveSubscriptions).IsEqualTo(0).Because(plan.Key);
        }
    }

    /// <summary>Recording a long chain of operators subscribes to nothing until a terminal runs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Recording_SubscribesToNothingUntilATerminalRuns()
    {
        using var inner = new ReactiveList<LiveQueryRow>();
        var source = new LiveQueryCountingList<LiveQueryRow>(inner);

        var query = source.Live.Where(static r => r.Tag != 0).Select(static r => r with { Rank = r.Rank + 1 }).OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(1).Take(ItemCount);

        await Assert.That(source.Subscriptions).IsEqualTo(0);
        using var view = query.ToView(Sequencer.Immediate, 0);
        await Assert.That(source.Subscriptions).IsEqualTo(1);
    }

    /// <summary>An ordered window publishes changes for the completed batch rather than every intermediate slice.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedWindow_AddRange_ReconcilesOnce()
    {
        const int FirstAdded = 5;
        const int LastAdded = 6;
        using ReactiveList<int> list = [1, 2, 3, 4];
        using var view = list.Live.OrderByDescending(static value => value).Take(TestData.TestValueTwo).ToView(Sequencer.Immediate, 0);
        var events = 0;
        view.CollectionChanged += (_, _) => events++;

        list.AddRange([FirstAdded, LastAdded]);

        await Assert.That(view.ToArray()).IsEquivalentTo([LastAdded, FirstAdded], CollectionOrdering.Matching);
        await Assert.That(events).IsEqualTo(TestData.TestValueTwo);
    }

    /// <summary>Adds a few items to a list.</summary>
    /// <param name="list">The list.</param>
    private static void Populate(ReactiveList<LiveQueryRow> list)
    {
        for (var i = 0; i < ItemCount; i++)
        {
            list.Add(new(i, i % TestData.TestValueTwo, i % TestData.TestValueThree));
        }
    }

    /// <summary>Adds a few items to a sharded list.</summary>
    /// <param name="list">The list.</param>
    private static void Populate(QuaternaryList<LiveQueryRow> list)
    {
        for (var i = 0; i < ItemCount; i++)
        {
            list.Add(new(i, i % TestData.TestValueTwo, i % TestData.TestValueThree));
        }
    }
}
