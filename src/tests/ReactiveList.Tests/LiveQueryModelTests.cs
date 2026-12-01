// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Model-based tests that check every operator combination converges to the LINQ result for each source type.</summary>
public class LiveQueryModelTests
{
    /// <summary>Views over an ordered list keep order and break ties in source order, whether created before or during the mutations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_QueriesMatchLinqIncludingTieOrder()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            foreach (var query in LiveQueryCases.Rows)
            {
                using var list = new ReactiveList<LiveQueryRow>();
                var nextId = 0;
                using var early = query.Build(list.Live);
                var half = script.Length / TestData.TestValueTwo;
                for (var i = 0; i < half; i++)
                {
                    LiveQueryOps.Apply(list, script[i], ref nextId);
                }

                using var late = query.Build(list.Live);
                for (var i = half; i < script.Length; i++)
                {
                    LiveQueryOps.Apply(list, script[i], ref nextId);
                }

                await LiveQueryModelCheck.AssertConvergedAsync(early, query, list.ToArray, true, script);
                await LiveQueryModelCheck.AssertConvergedAsync(late, query, list.ToArray, true, script);
            }
        }
    }

    /// <summary>Views over a sharded list agree with LINQ on content and on the sort key sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_QueriesMatchLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            foreach (var query in LiveQueryCases.Rows)
            {
                using var list = new QuaternaryList<LiveQueryRow>();
                var nextId = 0;
                using var early = query.Build(list.Live);
                var half = script.Length / TestData.TestValueTwo;
                for (var i = 0; i < half; i++)
                {
                    LiveQueryOps.Apply(list, script[i], ref nextId);
                }

                using var late = query.Build(list.Live);
                for (var i = half; i < script.Length; i++)
                {
                    LiveQueryOps.Apply(list, script[i], ref nextId);
                }

                await LiveQueryModelCheck.AssertConvergedAsync(early, query, list.ToArray, false, script);
                await LiveQueryModelCheck.AssertConvergedAsync(late, query, list.ToArray, false, script);
            }
        }
    }

    /// <summary>Views over a sharded dictionary agree with LINQ on content and on the sort key sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryDictionary_QueriesMatchLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            foreach (var query in LiveQueryCases.Entries)
            {
                using var dictionary = new QuaternaryDictionary<int, LiveQueryRow>();
                var nextId = 0;
                using var early = query.Build(dictionary.Live);
                var half = script.Length / TestData.TestValueTwo;
                for (var i = 0; i < half; i++)
                {
                    LiveQueryOps.Apply(dictionary, script[i], ref nextId);
                }

                using var late = query.Build(dictionary.Live);
                for (var i = half; i < script.Length; i++)
                {
                    LiveQueryOps.Apply(dictionary, script[i], ref nextId);
                }

                await LiveQueryModelCheck.AssertConvergedAsync(early, query, dictionary.ToArray, false, script);
                await LiveQueryModelCheck.AssertConvergedAsync(late, query, dictionary.ToArray, false, script);
            }
        }
    }

    /// <summary>Replacing a key in an add range updates a live view and count without adding a second entry.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryDictionary_AddRangeReplacingKey_UpdatesViewAndCount()
    {
        using var dictionary = new QuaternaryDictionary<int, int> { { 1, TestData.TestValueTwo } };
        var query = dictionary.Live.Where(static entry => entry.Value == TestData.TestValueTwo);
        using var view = query.ToView(Sequencer.Immediate);
        var count = new LiveQueryRecorder<int>();
        using var subscription = query.Count().Subscribe(count);

        dictionary.AddRange([new(1, TestData.TestValueThree), new(1, TestData.TestValueFour)]);

        await TestWaitHelpers.WaitUntilAsync(() => view.Count == 0 && count.Values.LastOrDefault() == 0);
        await Assert.That(count.Values).IsEquivalentTo([1, 0], CollectionOrdering.Matching);
    }

    /// <summary>Grouped views over an ordered list hold the LINQ groups with members in query order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_GroupsMatchLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            using var list = new ReactiveList<LiveQueryRow>();
            var nextId = 0;
            using var plain = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
            using var ordered = list.Live.Where(static r => r.Tag != TestData.TestValueThree).OrderBy(static r => r.Rank).GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
            foreach (var op in script)
            {
                LiveQueryOps.Apply(list, op, ref nextId);
            }

            await AssertGroupsAsync(plain, () => Expected(list.ToArray().GroupBy(static r => r.Tag)));
            await AssertGroupsAsync(
                ordered,
                () => Expected(list.ToArray()
                    .Where(static r => r.Tag != TestData.TestValueThree)
                    .OrderBy(static r => r.Rank)
                    .GroupBy(static r => r.Tag)));
        }
    }

    /// <summary>Grouped views over a sharded list hold the LINQ groups, with members compared as sets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_GroupsMatchLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            using var list = new QuaternaryList<LiveQueryRow>();
            var nextId = 0;
            using var grouped = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
            foreach (var op in script)
            {
                LiveQueryOps.Apply(list, op, ref nextId);
            }

            await TestWaitHelpers.WaitUntilAsync(() => GroupsMatch(grouped, Expected(list.ToArray().GroupBy(static r => r.Tag)), false));
        }
    }

    /// <summary>A take count that arrives later opens the window as it changes, and the view follows the LINQ slice.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicWindow_FollowsTheObservableCounts()
    {
        LiveQueryRow[] rows = [new(1, 0, 0), new(TestData.TestValueTwo, 0, 1), new(TestData.TestValueThree, 0, TestData.TestValueTwo), new(TestData.TestValueFour, 0, TestData.TestValueThree)];
        using var list = new ReactiveList<LiveQueryRow>(rows);
        using var quaternary = new QuaternaryList<LiveQueryRow>();
        quaternary.AddRange(rows);
        var take = new Signal<int>();
        var skip = new Signal<int>();
        using var fromList = list.Live.OrderBy(static r => r.Rank).Skip(skip).Take(take).ToView(Sequencer.Immediate, 0);
        using var fromQuaternary = quaternary.Live.OrderBy(static r => r.Rank).Skip(skip).Take(take).ToView(Sequencer.Immediate, 0);

        await Assert.That(fromList.Count).IsEqualTo(0);
        take.OnNext(TestData.TestValueTwo);
        skip.OnNext(1);
        await WaitForIdsAsync(fromList, fromQuaternary, [TestData.TestValueTwo, TestData.TestValueThree]);
        take.OnNext(TestData.TestValueThree);
        await WaitForIdsAsync(fromList, fromQuaternary, [TestData.TestValueTwo, TestData.TestValueThree, TestData.TestValueFour]);
        skip.OnNext(0);
        await WaitForIdsAsync(fromList, fromQuaternary, [1, TestData.TestValueTwo, TestData.TestValueThree]);
    }

    /// <summary>Windows whose skip and take change between mutations follow the LINQ slice of the totally ordered rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObservableWindows_ChangingBetweenMutations_FollowLinq()
    {
        foreach (var script in LiveQueryModelCheck.SampleScripts())
        {
            using var list = new ReactiveList<LiveQueryRow>();
            using var sharded = new QuaternaryList<LiveQueryRow>();
            var skip = new Signal<int>();
            var take = new Signal<int>();
            using var fromList = list.Live.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(skip).Take(take).ToView(Sequencer.Immediate, 0);
            using var fromSharded = sharded.Live.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(skip).Take(take).ToView(Sequencer.Immediate, 0);
            var skipped = 0;
            var taken = TestData.TestValueThree;
            skip.OnNext(skipped);
            take.OnNext(taken);
            var listId = 0;
            var shardedId = 0;
            for (var i = 0; i < script.Length; i++)
            {
                LiveQueryOps.Apply(list, script[i], ref listId);
                LiveQueryOps.Apply(sharded, script[i], ref shardedId);
                if (script[i].B % TestData.TestValueThree == 0)
                {
                    skipped = script[i].A % TestData.TestValueFive;
                    skip.OnNext(skipped);
                }
                else if (script[i].B % TestData.TestValueFour == 0)
                {
                    taken = script[i].A % TestData.TestValueFive;
                    take.OnNext(taken);
                }
            }

            await TestWaitHelpers.WaitUntilAsync(() => SameWindow(fromList, list.ToArray(), skipped, taken));
            await TestWaitHelpers.WaitUntilAsync(() => SameWindow(fromSharded, sharded.ToArray(), skipped, taken));
        }
    }

    /// <summary>Tells whether a windowed view holds the LINQ window of the totally ordered rows.</summary>
    /// <param name="view">The view.</param>
    /// <param name="rows">The source rows.</param>
    /// <param name="skip">The number of rows skipped.</param>
    /// <param name="take">The most rows taken.</param>
    /// <returns><see langword="true"/> when the view agrees.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SameWindow(LiveView<LiveQueryRow> view, LiveQueryRow[] rows, int skip, int take) =>
        view.SequenceEqual(rows.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(skip).Take(take));

    /// <summary>Waits until both views hold the expected identities in order.</summary>
    /// <param name="first">The first view.</param>
    /// <param name="second">The second view.</param>
    /// <param name="ids">The expected identities.</param>
    /// <returns>A task that completes when both agree.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task WaitForIdsAsync(LiveView<LiveQueryRow> first, LiveView<LiveQueryRow> second, int[] ids) =>
        TestWaitHelpers.WaitUntilAsync(() => first.Select(static r => r.Id).SequenceEqual(ids) && second.Select(static r => r.Id).SequenceEqual(ids));

    /// <summary>Waits until a grouped view holds the expected groups in order.</summary>
    /// <param name="view">The grouped view.</param>
    /// <param name="expected">Computes the expected groups.</param>
    /// <returns>A task that completes when the view agrees.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task AssertGroupsAsync(LiveGroupView<int, LiveQueryRow> view, Func<KeyValuePair<int, LiveQueryRow[]>[]> expected) =>
        TestWaitHelpers.WaitUntilAsync(() => GroupsMatch(view, expected(), true));

    /// <summary>Captures LINQ groups in their order.</summary>
    /// <param name="groups">The groups.</param>
    /// <returns>The key and members of each group, in the order LINQ produced them.</returns>
    private static KeyValuePair<int, LiveQueryRow[]>[] Expected(IEnumerable<IGrouping<int, LiveQueryRow>> groups) =>
        [.. groups.Select(static g => new KeyValuePair<int, LiveQueryRow[]>(g.Key, [.. g]))];

    /// <summary>Tells whether a grouped view holds the expected groups.</summary>
    /// <param name="view">The grouped view.</param>
    /// <param name="expected">The expected groups, in the expected order.</param>
    /// <param name="strict">Whether the groups and their members must be in the expected order, as they are for an ordered source.</param>
    /// <returns><see langword="true"/> when the groups agree.</returns>
    private static bool GroupsMatch(LiveGroupView<int, LiveQueryRow> view, KeyValuePair<int, LiveQueryRow[]>[] expected, bool strict)
    {
        var actualKeys = view.Groups.Select(static g => g.Key).ToArray();
        if (view.Count != expected.Length || actualKeys.Length != expected.Length)
        {
            return false;
        }

        if (strict && (!actualKeys.SequenceEqual(expected.Select(static pair => pair.Key)) || !view.Keys.SequenceEqual(actualKeys) || !view.Select(static pair => pair.Key).SequenceEqual(actualKeys)))
        {
            return false;
        }

        foreach (var (key, members) in expected)
        {
            if (!view.TryGetValue(key, out var actual))
            {
                return false;
            }

            var agrees = strict
                ? actual.SequenceEqual(members)
                : actual.Select(static r => r.Id).Order().SequenceEqual(members.Select(static r => r.Id).Order());
            if (!agrees)
            {
                return false;
            }
        }

        return true;
    }
}
