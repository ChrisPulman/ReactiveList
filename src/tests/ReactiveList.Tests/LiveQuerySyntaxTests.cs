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
