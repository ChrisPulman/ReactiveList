// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Linq;

namespace ReactiveList.Tests;

/// <summary>Checks that C# query syntax binds to the live query by pattern and never to LINQ, even with <c>System.Linq</c> in scope.</summary>
public class LiveQuerySyntaxTests
{
    /// <summary>The tag some queries keep.</summary>
    private const int KeptTag = TestData.TestValueTwo;

    /// <summary>A where clause and an ordering compile and run against the live query.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WhereOrderBy_QuerySyntaxBindsToTheLiveQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, KeptTag, TestData.TestValueTwo), new(1, 0, 0), new(TestData.TestValueTwo, KeptTag, 1)]);

        var query = from row in list.Live
                    where row.Tag == KeptTag
                    orderby row.Rank
                    select row;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual([TestData.TestValueTwo, 0]));
    }

    /// <summary>A secondary ordering clause binds to the ThenBy members.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderByThenByDescending_QuerySyntaxBindsToTheLiveQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 1, 0), new(1, 0, 0), new(TestData.TestValueTwo, 0, 1)]);

        var query = from row in list.Live
                    orderby row.Rank, row.Tag descending
                    select row;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual([0, 1, TestData.TestValueTwo]));
    }

    /// <summary>A projection binds to the Select member.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Select_QuerySyntaxBindsToTheLiveQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(1, 0, 0), new(TestData.TestValueTwo, 0, 0)]);

        var query = from row in list.Live
                    where row.Id > 1
                    select row.Id * TestData.TestValueTen;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual([TestData.TestValueTwenty]));
    }

    /// <summary>A grouping clause binds to the GroupBy member.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupBy_QuerySyntaxBindsToTheLiveQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 1, 0), new(1, 0, 0), new(TestData.TestValueTwo, 1, 0)]);

        var query = from row in list.Live
                    group row by row.Tag;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueTwo && view[1].Count == TestData.TestValueTwo);
    }

    /// <summary>A second from clause binds to the SelectMany member and merges the inner observables.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SelectMany_QuerySyntaxBindsToTheLiveQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(1, 0, 0)]);
        var inner = new Signal<int>();
        var recorder = new LiveQueryRecorder<int>();

        var query = from row in list.Live
                    from value in inner
                    select value + row.Id;
        using var subscription = query.Subscribe(recorder);
        inner.OnNext(TestData.TestValueTen);

        await TestWaitHelpers.WaitUntilAsync(() => recorder.Values.SequenceEqual([TestData.TestValueTen + 1]));
    }

    /// <summary>A projection after an ordering clause compiles and projects the ordered items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderBySelect_QuerySyntaxProjectsTheOrderedItems()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, TestData.TestValueTwo), new(1, 0, 0), new(TestData.TestValueTwo, 0, 1)]);

        var query = from row in list.Live
                    orderby row.Rank
                    select row.Id;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual([1, TestData.TestValueTwo, 0]));
    }

    /// <summary>A where clause after an ordering clause filters and keeps the order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderByWhere_QuerySyntaxFiltersAndKeepsTheOrder()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, KeptTag, TestData.TestValueTwo), new(1, 0, 0), new(TestData.TestValueTwo, KeptTag, 1)]);

        var query = from row in list.Live
                    orderby row.Rank
                    where row.Tag == KeptTag
                    select row;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Select(static r => r.Id).SequenceEqual([TestData.TestValueTwo, 0]));
    }

    /// <summary>A grouping clause with an element projects the elements into the groups.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupByElement_QuerySyntaxHoldsTheElements()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 1, 0), new(1, 0, 0), new(TestData.TestValueTwo, 1, 0)]);

        var query = from row in list.Live
                    orderby row.Id descending
                    group row.Id by row.Tag;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Groups.Select(static g => g.Key).SequenceEqual([1, 0]) && view[1].SequenceEqual([TestData.TestValueTwo, 0]));
    }

    /// <summary>A projection after a window written with method syntax continues in query syntax.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SelectAfterWindow_QuerySyntaxBindsToTheWindowedQuery()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, TestData.TestValueTwo), new(1, 0, 0), new(TestData.TestValueTwo, 0, 1)]);

        var query = from row in list.Live.OrderBy(static r => r.Rank).Skip(1).Take(TestData.TestValueTwo)
                    select row.Id * TestData.TestValueTen;
        using var view = query.ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual([TestData.TestValueTwenty, 0]));
    }

    /// <summary>The live query of a dictionary resolves to the dictionary overload and its clauses bind in query syntax.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_LiveResolvesWithoutAmbiguity()
    {
        using var dictionary = new QuaternaryDictionary<int, LiveQueryRow>();
        dictionary.AddRange([new(1, new(1, 0, TestData.TestValueTwo)), new(TestData.TestValueTwo, new(TestData.TestValueTwo, 0, 0))]);

        var query = from entry in dictionary.Live
                    orderby entry.Value.Rank
                    select entry.Key;
        using var view = query.ToView(Sequencer.Immediate, 0);
        var observed = dictionary.Live.ObserveValue(1);
        var recorder = new LiveQueryRecorder<LiveValue<LiveQueryRow>>();
        using var subscription = observed.Subscribe(recorder);

        await TestWaitHelpers.WaitUntilAsync(() => view.SequenceEqual([TestData.TestValueTwo, 1]) && recorder.Last.Found);
    }

    /// <summary>LINQ operators still bind to plain enumerables in the same file, so the live query adds no ambiguity.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LinqOverEnumerables_StillBindsToEnumerable()
    {
        int[] numbers = [TestData.TestValueThree, 1, TestData.TestValueTwo];

        var sorted = numbers.Where(static n => n > 0).Order().ToArray();

        await Assert.That(sorted).IsEquivalentTo([1, TestData.TestValueTwo, TestData.TestValueThree]);
    }
}
