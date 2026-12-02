// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks that skips, takes, filters, projections and orderings compose like LINQ and still run as one view over one subscription.</summary>
public class LiveQueryComposeTests
{
    /// <summary>The number of rows the sources hold.</summary>
    private const int RowCount = 12;

    /// <summary>The number of rows the throttled view test removes.</summary>
    private const int RowRemovals = TestData.TestValueFour;

    /// <summary>The number of distinct tags.</summary>
    private const int Tags = TestData.TestValueThree;

    /// <summary>The number of distinct ranks.</summary>
    private const int Ranks = TestData.TestValueFive;

    /// <summary>The factor a projection multiplies an identity by.</summary>
    private const int Scale = TestData.TestValueTen;

    /// <summary>Rows with repeated tags and ranks, so orderings have ties and every window cuts through them.</summary>
    private static readonly LiveQueryRow[] Rows = CreateRows();

    /// <summary>The windows to compare with LINQ: a name, the way each is built, and the LINQ result over the totally ordered rows.</summary>
    private static readonly WindowCase[] Windows =
    [
        new("take then skip", static q => q.Take(TestData.TestValueTen).Skip(TestData.TestValueTwo), static s => s.Take(TestData.TestValueTen).Skip(TestData.TestValueTwo)),
        new("skip then take", static q => q.Skip(TestData.TestValueTwo).Take(TestData.TestValueThree), static s => s.Skip(TestData.TestValueTwo).Take(TestData.TestValueThree)),
        new("skip then skip", static q => q.Skip(1).Skip(TestData.TestValueTwo), static s => s.Skip(1).Skip(TestData.TestValueTwo)),
        new("take then take", static q => q.Take(TestData.TestValueFive).Take(TestData.TestValueThree), static s => s.Take(TestData.TestValueFive).Take(TestData.TestValueThree)),
        new("take then bigger skip", static q => q.Take(TestData.TestValueThree).Skip(TestData.TestValueFive), static s => s.Take(TestData.TestValueThree).Skip(TestData.TestValueFive)),
        new("skip take skip", static q => q.Skip(1).Take(TestData.TestValueTen).Skip(TestData.TestValueTwo), static s => s.Skip(1).Take(TestData.TestValueTen).Skip(TestData.TestValueTwo)),
    ];

    /// <summary>Skips and takes recorded one after the other give what LINQ gives, over every kind of source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Windows_ComposeLikeLinq()
    {
        foreach (var window in Windows)
        {
            var expected = window.Expect(TotalOrder(Rows)).Select(static r => r.Id).ToArray();
            using var list = new ReactiveList<LiveQueryRow>(Rows);
            using var sharded = new QuaternaryList<LiveQueryRow>();
            sharded.AddRange(Rows);

            using var fromList = window.Build(TotalOrder(list.Live)).ToView(Sequencer.Immediate, 0);
            using var fromSharded = window.Build(TotalOrder(sharded.Live)).ToView(Sequencer.Immediate, 0);

            await TestWaitHelpers.WaitUntilAsync(() => Ids(fromList).SequenceEqual(expected) && Ids(fromSharded).SequenceEqual(expected));
            await Assert.That(Ids(fromList)).IsEquivalentTo(expected, CollectionOrdering.Matching).Because(window.Name);
            await Assert.That(Ids(fromSharded)).IsEquivalentTo(expected, CollectionOrdering.Matching).Because(window.Name);
        }
    }

    /// <summary>A skip that follows a take, with either supplied over time, composes like LINQ as the values change.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObservableWindows_ComposeLikeLinq()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows);
        var take = new Signal<int>();
        var skip = new Signal<int>();
        using var view = TotalOrder(list.Live).Take(take).Skip(skip).ToView(Sequencer.Immediate, 0);
        var ordered = TotalOrder(Rows).Select(static r => r.Id).ToArray();

        await Assert.That(view.Count).IsEqualTo(0);
        take.OnNext(TestData.TestValueSeven);
        skip.OnNext(TestData.TestValueTwo);
        await TestWaitHelpers.WaitUntilAsync(() => Ids(view).SequenceEqual(ordered.Take(TestData.TestValueSeven).Skip(TestData.TestValueTwo)));

        skip.OnNext(TestData.TestValueTen);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == 0);

        skip.OnNext(1);
        take.OnNext(TestData.TestValueFive);
        await TestWaitHelpers.WaitUntilAsync(() => Ids(view).SequenceEqual(ordered.Take(TestData.TestValueFive).Skip(1)));
    }

    /// <summary>Where, OrderBy, Skip, Take and Select chained in method syntax give the LINQ result over every kind of source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Chain_MethodSyntax_MatchesLinq()
    {
        var expected = TotalOrder(Rows.Where(static r => r.Tag != 0)).Skip(1).Take(TestData.TestValueFive).Select(static r => r.Id * Scale).ToArray();
        using var list = new ReactiveList<LiveQueryRow>(Rows);
        using var sharded = new QuaternaryList<LiveQueryRow>();
        sharded.AddRange(Rows);
        using var dictionary = new QuaternaryDictionary<int, LiveQueryRow>();
        dictionary.AddRange(Rows.Select(static r => new KeyValuePair<int, LiveQueryRow>(r.Id, r)));

        using var fromList = TotalOrder(list.Live.Where(static r => r.Tag != 0)).Skip(1).Take(TestData.TestValueFive).Select(static r => r.Id * Scale).ToView(Sequencer.Immediate, 0);
        using var fromSharded = TotalOrder(sharded.Live.Where(static r => r.Tag != 0)).Skip(1).Take(TestData.TestValueFive).Select(static r => r.Id * Scale).ToView(Sequencer.Immediate, 0);
        using var fromDictionary = dictionary.Live
            .Where(static kv => kv.Value.Tag != 0)
            .OrderBy(static kv => kv.Value.Rank)
            .ThenBy(static kv => kv.Key)
            .Skip(1)
            .Take(TestData.TestValueFive)
            .Select(static kv => kv.Key * Scale)
            .ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => fromList.SequenceEqual(expected) && fromSharded.SequenceEqual(expected) && fromDictionary.SequenceEqual(expected));
    }

    /// <summary>The same chain written in query syntax compiles and gives the LINQ result.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Chain_QuerySyntax_MatchesLinq()
    {
        var expected = (from r in Rows where r.Tag != 0 orderby r.Rank, r.Id select r.Id * Scale).ToArray();
        using var list = new ReactiveList<LiveQueryRow>(Rows);

        var query = from r in list.Live
                    where r.Tag != 0
                    orderby r.Rank, r.Id
                    select r.Id * Scale;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual(expected));
    }

    /// <summary>A projection after a window keeps the window, and a skip or take after it applies to the same sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SelectAfterWindow_KeepsTheWindow()
    {
        var expected = TotalOrder(Rows).Skip(1).Take(TestData.TestValueSix).Select(static r => r.Id).Skip(1).Take(TestData.TestValueTwo).ToArray();
        using var list = new ReactiveList<LiveQueryRow>(Rows);

        using var view = TotalOrder(list.Live).Skip(1).Take(TestData.TestValueSix).Select(static r => r.Id).Skip(1).Take(TestData.TestValueTwo).ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual(expected));
    }

    /// <summary>A projection after an ordering can be ordered again, with the earlier order breaking ties, as LINQ's stable ordering does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderByAfterSelect_BreaksTiesWithTheEarlierOrder()
    {
        var expected = Rows.OrderBy(static r => r.Id % TestData.TestValueFour).ThenBy(static r => r.Id).Select(static r => r.Tag).Order().ToArray();
        using var list = new ReactiveList<LiveQueryRow>(Rows);
        using var sharded = new QuaternaryList<LiveQueryRow>();
        sharded.AddRange(Rows);

        using var fromList = ByIdModulo(list.Live).Select(static r => r.Tag).OrderBy(static tag => tag).ToView(Sequencer.Immediate, 0);
        using var fromSharded = ByIdModulo(sharded.Live).Select(static r => r.Tag).OrderBy(static tag => tag).ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => fromList.SequenceEqual(expected) && fromSharded.SequenceEqual(expected));
    }

    /// <summary>A filter, count, containment test and grouping after a projection that follows an ordering see the projected items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OperatorsAfterAnOrderedSelect_SeeTheProjectedItems()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows);
        var projected = TotalOrder(list.Live).Select(static r => r.Id);
        var count = new LiveQueryRecorder<int>();
        var contains = new LiveQueryRecorder<bool>();
        using var subscriptions = new MultipleDisposable
        {
            projected.Where(static id => id > TestData.TestValueFive).Count().Subscribe(count),
            projected.Contains(TestData.TestValueThree).Subscribe(contains),
        };
        using var filtered = projected.Where(static id => id > TestData.TestValueFive).ToView(Sequencer.Immediate, 0);
        using var grouped = projected.OrderBy(static id => id).GroupBy(static id => id % Tags).ToView(Sequencer.Immediate, 0);

        var ordered = TotalOrder(Rows).Select(static r => r.Id).ToArray();
        await TestWaitHelpers.WaitUntilAsync(() => filtered.SequenceEqual(ordered.Where(static id => id > TestData.TestValueFive)));
        await TestWaitHelpers.WaitUntilAsync(() => count.Last == ordered.Count(static id => id > TestData.TestValueFive) && contains.Last);
        await TestWaitHelpers.WaitUntilAsync(() => grouped.Count == Tags && grouped[0].SequenceEqual(ordered.Order().Where(static id => id % Tags == 0)));
    }

    /// <summary>A projected query over live data follows changes to the source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedSelect_FollowsSourceChanges()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows);
        using var view = TotalOrder(list.Live).Select(static r => r.Id).ToView(Sequencer.Immediate, 0);

        list.Add(new(RowCount, 0, 0));
        list.RemoveAt(0);
        list[1] = new(RowCount + 1, Tags - 1, Ranks - 1);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual(TotalOrder(list.ToArray()).Select(static r => r.Id)));
    }

    /// <summary>A view created with the default scheduler and throttle catches up with the source and settles on the final state.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefaultThrottledView_SettlesOnTheFinalState()
    {
        using var list = new ReactiveList<LiveQueryRow>(Rows);
        using var sharded = new QuaternaryList<LiveQueryRow>();
        sharded.AddRange(Rows);
        using var fromList = TotalOrder(list.Live).Take(TestData.TestValueFive).ToView();
        using var fromSharded = TotalOrder(sharded.Live).Take(TestData.TestValueFive).ToView();

        for (var i = 0; i < RowRemovals; i++)
        {
            list.RemoveAt(0);
            _ = sharded.Remove(Rows[i]);
        }

        var expected = TotalOrder(list.ToArray()).Take(TestData.TestValueFive).Select(static r => r.Id).ToArray();
        await TestWaitHelpers.WaitUntilAsync(() => Ids(fromList).SequenceEqual(expected) && Ids(fromSharded).SequenceEqual(expected));
    }

    /// <summary>Orders rows by rank and then by identity, which is a total order.</summary>
    /// <param name="query">The query to order.</param>
    /// <returns>The ordered query.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OrderedLiveQuery<LiveQueryRow> TotalOrder(LiveQuery<LiveQueryRow> query) =>
        query.OrderBy(static r => r.Rank).ThenBy(static r => r.Id);

    /// <summary>Orders rows by rank and then by identity, which is a total order.</summary>
    /// <param name="rows">The rows to order.</param>
    /// <returns>The ordered rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IOrderedEnumerable<LiveQueryRow> TotalOrder(IEnumerable<LiveQueryRow> rows) =>
        rows.OrderBy(static r => r.Rank).ThenBy(static r => r.Id);

    /// <summary>Orders rows by the remainder of their identity, then by identity.</summary>
    /// <param name="query">The query to order.</param>
    /// <returns>The ordered query.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OrderedLiveQuery<LiveQueryRow> ByIdModulo(LiveQuery<LiveQueryRow> query) =>
        query.OrderBy(static r => r.Id % TestData.TestValueFour).ThenBy(static r => r.Id);

    /// <summary>Reads the identities of the rows of a view.</summary>
    /// <param name="view">The view.</param>
    /// <returns>The identities in view order.</returns>
    private static int[] Ids(LiveView<LiveQueryRow> view) => [.. view.Select(static r => r.Id)];

    /// <summary>Creates rows with repeated tags and ranks.</summary>
    /// <returns>The rows.</returns>
    private static LiveQueryRow[] CreateRows()
    {
        var rows = new LiveQueryRow[RowCount];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new(i, i % Tags, i * TestData.TestValueSeven % Ranks);
        }

        return rows;
    }

    /// <summary>A way of windowing an ordered query and the LINQ result it must give.</summary>
    /// <param name="Name">The name of the case.</param>
    /// <param name="Build">Applies the skips and takes to a live query.</param>
    /// <param name="Expect">Applies the same skips and takes to the ordered rows.</param>
    private sealed record WindowCase(
        string Name,
        Func<OrderedLiveQuery<LiveQueryRow>, WindowedLiveQuery<LiveQueryRow>> Build,
        Func<IOrderedEnumerable<LiveQueryRow>, IEnumerable<LiveQueryRow>> Expect);
}
