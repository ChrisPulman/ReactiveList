// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the members of the live views, whichever engine sits behind them.</summary>
public class LiveViewFacadeTests
{
    /// <summary>A view over an ordered list exposes its items, events, reset limit and refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ListView_ExposesItsMembers()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        using var view = list.Live.ToView(Sequencer.Immediate, 0);

        await ExerciseAsync(view, () => list.Add(new(1, 1, 1)));
    }

    /// <summary>A view over a sharded list with an ordering exposes its items, events, reset limit and refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedShardedView_ExposesItsMembers()
    {
        using var list = new QuaternaryList<LiveQueryRow> { new(0, 0, 0) };
        using var view = list.Live.OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0);

        await ExerciseAsync(view, () => list.Add(new(1, 1, 1)));
    }

    /// <summary>A plain filtered view over a sharded list exposes its items, events, reset limit and refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilteredShardedView_ExposesItsMembers()
    {
        using var list = new QuaternaryList<LiveQueryRow> { new(0, 0, 0) };
        using var view = list.Live.Where(static r => r.Tag >= 0).ToView(Sequencer.Immediate, 0);

        await ExerciseAsync(view, () => list.Add(new(1, 1, 1)));
    }

    /// <summary>A view that projects an ordered query exposes its items, events, reset limit and refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProjectedView_ExposesItsMembers()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        using var view = list.Live.OrderBy(static r => r.Rank).Select(static r => r.Id).ToView(Sequencer.Immediate, 0);

        await ExerciseAsync(view, () => list.Add(new(1, 1, 1)));
    }

    /// <summary>A grouped view exposes its groups, events, reset limit and refresh.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupView_ExposesItsMembers()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        using var view = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
        var collectionEvents = 0;
        var propertyEvents = 0;
        NotifyCollectionChangedEventHandler onCollection = (_, _) => Interlocked.Increment(ref collectionEvents);
        PropertyChangedEventHandler onProperty = (_, _) => Interlocked.Increment(ref propertyEvents);
        view.CollectionChanged += onCollection;
        view.PropertyChanged += onProperty;

        list.Add(new(1, 1, 1));

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueTwo && Volatile.Read(ref collectionEvents) > 0 && Volatile.Read(ref propertyEvents) > 0);
        view.CollectionChanged -= onCollection;
        view.PropertyChanged -= onProperty;
        view.BatchResetLimit = TestData.TestValueFive;
        await Assert.That(view.BatchResetLimit).IsEqualTo(TestData.TestValueFive);
        await Assert.That(() => view.BatchResetLimit = -1).Throws<ArgumentOutOfRangeException>();
        await Assert.That(view.Items).IsEqualTo(view.Groups);
        await Assert.That(view.Keys.Order()).IsEquivalentTo([0, 1], CollectionOrdering.Matching);
        await Assert.That(view.Values.Count()).IsEqualTo(TestData.TestValueTwo);
        await Assert.That(view[1].Count).IsEqualTo(1);
        await Assert.That(view[1][0].Id).IsEqualTo(1);
        await Assert.That(view.ContainsKey(0)).IsTrue();
        await Assert.That(view.TryGetValue(TestData.TestValueNinetyNine, out var missing)).IsFalse();
        await Assert.That(missing.Count).IsEqualTo(0);
        await Assert.That(() => view[TestData.TestValueNinetyNine]).Throws<KeyNotFoundException>();
        await Assert.That(CountPairs(view)).IsEqualTo(TestData.TestValueTwo);
        await Assert.That(CountObjects(view)).IsEqualTo(TestData.TestValueTwo);
        await Assert.That(CountMembers(view[1])).IsEqualTo(1);

        view.Refresh();

        await Assert.That(view.Count).IsEqualTo(TestData.TestValueTwo);
        ReadOnlyObservableCollection<ReactiveGroup<int, LiveQueryRow>>? assigned = null;
        _ = view.ToProperty(groups => assigned = groups);
        await Assert.That(assigned).IsEqualTo(view.Groups);
        await Assert.That(view.ToProperty(out var collection)).IsEqualTo(view);
        await Assert.That(collection).IsEqualTo(view.Groups);
    }

    /// <summary>Disposing a grouped view over a list stops it from following the source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupView_Disposed_StopsFollowingTheSource()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var view = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
        view.Dispose();

        view.Refresh();
        list.Add(new(1, 1, 1));

        await Assert.That(view.Count).IsEqualTo(1);
    }

    /// <summary>Counts the pairs a grouped view enumerates through its generic enumerator.</summary>
    /// <param name="view">The view.</param>
    /// <returns>The number of pairs.</returns>
    private static int CountPairs(LiveGroupView<int, LiveQueryRow> view)
    {
        var count = 0;
        foreach (var unused in view)
        {
            _ = unused;
            count++;
        }

        return count;
    }

    /// <summary>Counts the pairs a grouped view enumerates through its non-generic enumerator.</summary>
    /// <param name="view">The view.</param>
    /// <returns>The number of pairs.</returns>
    private static int CountObjects(IEnumerable view)
    {
        var count = 0;
        foreach (var unused in view)
        {
            _ = unused;
            count++;
        }

        return count;
    }

    /// <summary>Counts the members of a group through its non-generic enumerator.</summary>
    /// <param name="members">The members.</param>
    /// <returns>The number of members.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CountMembers(IReadOnlyList<LiveQueryRow> members) => CountObjects(members);

    /// <summary>Runs the shared checks of every live view against one mutation of its source.</summary>
    /// <typeparam name="T">The item type of the view.</typeparam>
    /// <param name="view">The view.</param>
    /// <param name="mutate">Adds one item to the source.</param>
    /// <returns>A task that completes when the checks have run.</returns>
    private static async Task ExerciseAsync<T>(LiveView<T> view, Action mutate)
        where T : notnull
    {
        var collectionEvents = 0;
        var propertyEvents = 0;
        NotifyCollectionChangedEventHandler onCollection = (_, _) => Interlocked.Increment(ref collectionEvents);
        PropertyChangedEventHandler onProperty = (_, _) => Interlocked.Increment(ref propertyEvents);
        view.CollectionChanged += onCollection;
        view.PropertyChanged += onProperty;

        mutate();

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueTwo && Volatile.Read(ref collectionEvents) > 0 && Volatile.Read(ref propertyEvents) > 0);
        view.CollectionChanged -= onCollection;
        view.PropertyChanged -= onProperty;
        view.BatchResetLimit = TestData.TestValueFive;
        await Assert.That(view.BatchResetLimit).IsEqualTo(TestData.TestValueFive);
        await Assert.That(() => view.BatchResetLimit = -1).Throws<ArgumentOutOfRangeException>();
        await Assert.That(view.Items.Count).IsEqualTo(TestData.TestValueTwo);
        await Assert.That(view[0]).IsEqualTo(view.Items[0]);
        await Assert.That(CountObjects(view)).IsEqualTo(TestData.TestValueTwo);

        view.Refresh();

        await Assert.That(view.Count).IsEqualTo(TestData.TestValueTwo);
        ReadOnlyObservableCollection<T>? assigned = null;
        _ = view.ToProperty(items => assigned = items);
        await Assert.That(assigned).IsEqualTo(view.Items);
        await Assert.That(view.ToProperty(out var collection)).IsEqualTo(view);
        await Assert.That(collection).IsEqualTo(view.Items);
        view.Dispose();
    }
}
