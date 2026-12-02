// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks every overload a live query offers.</summary>
public class LiveQuerySurfaceTests
{
    /// <summary>The scale that lets one value carry an item identity and a value of its observable.</summary>
    private const int Scale = 10;

    /// <summary>The values the combining overload produces for the three rows, in ascending order.</summary>
    private static readonly int[] CombinedValues = [11, 22, 33];

    /// <summary>Every view creation overload produces a view with the expected items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToView_EveryOverload_FollowsTheSource()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        var plain = list.Live;
        var ordered = plain.OrderBy(static r => r.Rank);
        var windowed = ordered.Take(TestData.TestValueTwo);
        var grouped = plain.GroupBy(static r => r.Tag);
        using var plainDefault = plain.ToView();
        using var plainThrottled = plain.ToView(0);
        using var orderedDefault = ordered.ToView();
        using var orderedThrottled = ordered.ToView(0);
        using var orderedScheduled = ordered.ToView(Sequencer.Immediate);
        using var windowedDefault = windowed.ToView();
        using var windowedScheduled = windowed.ToView(Sequencer.Immediate);
        using var windowedThrottled = windowed.ToView(0);
        using var groupedDefault = grouped.ToView();
        using var groupedScheduled = grouped.ToView(Sequencer.Immediate);
        using var groupedThrottled = grouped.ToView(0);

        await TestWaitHelpers.WaitUntilAsync(() =>
            plainDefault.Count == TestData.TestValueThree
            && plainThrottled.Count == TestData.TestValueThree
            && orderedDefault.Count == TestData.TestValueThree
            && orderedThrottled.Count == TestData.TestValueThree
            && orderedScheduled.Count == TestData.TestValueThree
            && windowedDefault.Count == TestData.TestValueTwo
            && windowedScheduled.Count == TestData.TestValueTwo
            && windowedThrottled.Count == TestData.TestValueTwo
            && groupedDefault.Count == TestData.TestValueTwo
            && groupedScheduled.Count == TestData.TestValueTwo
            && groupedThrottled.Count == TestData.TestValueTwo);
        await Assert.That(orderedScheduled.Select(static r => r.Id)).IsEquivalentTo([TestData.TestValueThree, TestData.TestValueTwo, 1], CollectionOrdering.Matching);
    }

    /// <summary>Descending orders and tie breakers accept a comparer for their key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Orderings_WithComparers_FollowTheComparers()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        using var descending = list.Live.OrderByDescending(static r => r.Rank, Comparer<int>.Default).ToView(Sequencer.Immediate, 0);
        using var ascendingThenDescending = list.Live.OrderBy(static r => r.Tag).ThenByDescending(static r => r.Rank, Comparer<int>.Default).ToView(Sequencer.Immediate, 0);
        using var ascendingThenAscending = list.Live.OrderBy(static r => r.Tag).ThenBy(static r => r.Rank, Comparer<int>.Default).ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() =>
            descending.Count == TestData.TestValueThree
            && ascendingThenDescending.Count == TestData.TestValueThree
            && ascendingThenAscending.Count == TestData.TestValueThree);
        await Assert.That(descending.Select(static r => r.Id)).IsEquivalentTo([1, TestData.TestValueTwo, TestData.TestValueThree], CollectionOrdering.Matching);
        await Assert.That(ascendingThenDescending.Select(static r => r.Id)).IsEquivalentTo([1, TestData.TestValueThree, TestData.TestValueTwo], CollectionOrdering.Matching);
        await Assert.That(ascendingThenAscending.Select(static r => r.Id)).IsEquivalentTo([TestData.TestValueThree, 1, TestData.TestValueTwo], CollectionOrdering.Matching);
    }

    /// <summary>Skip and take counts that arrive over time open the window of an unordered query.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnorderedWindow_FollowsObservableCounts()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        var take = new Signal<int>();
        var skip = new Signal<int>();
        using var taken = list.Live.Take(take).ToView(Sequencer.Immediate, 0);
        using var skipped = list.Live.Skip(skip).ToView(Sequencer.Immediate, 0);

        take.OnNext(TestData.TestValueTwo);
        skip.OnNext(1);

        await TestWaitHelpers.WaitUntilAsync(() => taken.Count == TestData.TestValueTwo && skipped.Count == TestData.TestValueTwo);
    }

    /// <summary>A window whose count source fails or completes keeps the last count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WindowCounts_EndingOrFailing_KeepTheLastCount()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        var completing = new Signal<int>();
        var failing = new Signal<int>();
        using var completed = list.Live.Take(completing).ToView(Sequencer.Immediate, 0);
        using var failed = list.Live.Take(failing).ToView(Sequencer.Immediate, 0);
        using var everything = list.Live.ToView(Sequencer.Immediate, 0);
        completing.OnNext(1);
        failing.OnNext(1);
        await TestWaitHelpers.WaitUntilAsync(() => completed.Count == 1 && failed.Count == 1);

        completing.OnCompleted();
        failing.OnError(new InvalidOperationException("The count failed."));
        list.Add(new(TestData.TestValueFour, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => everything.Count == TestData.TestValueFour);
        await Assert.That(completed.Count).IsEqualTo(1);
        await Assert.That(failed.Count).IsEqualTo(1);
    }

    /// <summary>An ordered query merges the observables of its items, alone or combined with the item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedQuery_SelectMany_MergesItemObservables()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        var counter = new LiveQuerySubscriptionCounter();
        var plain = new LiveQueryRecorder<int>();
        var combined = new LiveQueryRecorder<int>();
        using var plainSubscription = list.Live.OrderBy(static r => r.Rank).SelectMany(counter.Observe).Subscribe(plain);
        using var combinedSubscription = list.Live.OrderBy(static r => r.Rank)
            .SelectMany(counter.Observe, static (row, id) => (row.Id * Scale) + id)
            .Subscribe(combined);

        await TestWaitHelpers.WaitUntilAsync(() => plain.Values.Length == TestData.TestValueThree && combined.Values.Length == TestData.TestValueThree);
        await Assert.That(plain.Values.Order()).IsEquivalentTo([1, TestData.TestValueTwo, TestData.TestValueThree], CollectionOrdering.Matching);
        await Assert.That(combined.Values.Order()).IsEquivalentTo(CombinedValues, CollectionOrdering.Matching);
    }

    /// <summary>A query merges item observables with and without an ordering through the combining overload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Query_SelectMany_CombinesItemsWithTheirValues()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        var counter = new LiveQuerySubscriptionCounter();
        var combined = new LiveQueryRecorder<int>();
        using var subscription = list.Live.SelectMany(counter.Observe, static (row, id) => (row.Id * Scale) + id).Subscribe(combined);

        await TestWaitHelpers.WaitUntilAsync(() => combined.Values.Length == TestData.TestValueThree);
        await Assert.That(combined.Values.Order()).IsEquivalentTo(CombinedValues, CollectionOrdering.Matching);
    }

    /// <summary>An ordered query reports whether it holds any item and whether it holds a given item.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedQuery_AnyAndContains_ReportMembership()
    {
        var first = new LiveQueryRow(1, 0, 0);
        using var list = new ReactiveList<LiveQueryRow>();
        var any = new LiveQueryRecorder<bool>();
        var contains = new LiveQueryRecorder<bool>();
        using var anySubscription = list.Live.OrderBy(static r => r.Rank).Any().Subscribe(any);
        using var containsSubscription = list.Live.OrderBy(static r => r.Rank).Contains(first).Subscribe(contains);
        await TestWaitHelpers.WaitUntilAsync(() => any.Values.Length > 0 && !any.Last && !contains.Last);

        list.Add(first);

        await TestWaitHelpers.WaitUntilAsync(() => any.Last && contains.Last);
    }

    /// <summary>A projection that follows an ordering can be ordered again, filtered, merged and tallied.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedProjection_SupportsFurtherOperators()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows());
        var merged = new LiveQueryRecorder<int>();
        var any = new LiveQueryRecorder<bool>();
        var count = new LiveQueryRecorder<int>();
        var projection = list.Live.OrderBy(static r => r.Rank).Select(static r => r.Id);
        using var view = projection.Select(static id => id * Scale).Where(static id => id > Scale).ToView(Sequencer.Immediate, 0);
        using var reordered = projection.OrderByDescending(static id => id).Select(static id => id + 1).ToView(Sequencer.Immediate, 0);
        using var mergedSubscription = projection.SelectMany(EmitOnce).Subscribe(merged);
        using var anySubscription = projection.Any(static id => id > TestData.TestValueTwo).Subscribe(any);
        using var countSubscription = projection.Count(static id => id > 1).Subscribe(count);

        await TestWaitHelpers.WaitUntilAsync(() =>
            view.Count == TestData.TestValueTwo
            && reordered.Count == TestData.TestValueThree
            && merged.Values.Length == TestData.TestValueThree
            && any.Last
            && count.Last == TestData.TestValueTwo);
        await Assert.That(reordered.Select(static id => id)).IsEquivalentTo([TestData.TestValueFour, TestData.TestValueThree, TestData.TestValueTwo], CollectionOrdering.Matching);
    }

    /// <summary>The value of a key can only be observed on a query made straight from a dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObserveValue_OnAnOrderedProjection_Throws()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();

        Func<IObservable<LiveValue<int>>> projected = () => dictionary.Live.OrderBy(static e => e.Key).Select(static e => e).ObserveValue(1);
        Func<IObservable<LiveValue<int>>> empty = static () => default(LiveQuery<KeyValuePair<int, int>>).ObserveValue(1);

        await Assert.That(projected).Throws<InvalidOperationException>();
        await Assert.That(empty).Throws<InvalidOperationException>();
    }

    /// <summary>Creates an observable that emits one value when subscribed.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The observable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IObservable<int> EmitOnce(int value) =>
        Signal.Create<int>(observer =>
        {
            observer.OnNext(value);
            return Scope.Empty;
        });

    /// <summary>Creates the rows the surface tests use.</summary>
    /// <returns>Three rows with distinct ranks and two tags.</returns>
    private static LiveQueryRow[] Rows() => [new(1, 0, TestData.TestValueTwo), new(TestData.TestValueTwo, 1, 1), new(TestData.TestValueThree, 0, 0)];
}
