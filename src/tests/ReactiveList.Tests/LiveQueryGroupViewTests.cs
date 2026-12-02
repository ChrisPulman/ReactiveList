// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Checks the order of the groups of a live group view and that its dictionary members can be read while the source changes.</summary>
public class LiveQueryGroupViewTests
{
    /// <summary>The number of writers that change the source while readers run.</summary>
    private const int Writers = 2;

    /// <summary>The number of changes each writer makes.</summary>
    private const int ChangesPerWriter = 400;

    /// <summary>The number of distinct group keys the writers use.</summary>
    private const int KeyCount = 12;

    /// <summary>Inserting an item whose key sorts first puts its group first, as LINQ orders groups by the first occurrence of the key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_InsertingAtTheFront_PutsThatGroupFirst()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 1, 0)]);
        using var view = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);

        list.Insert(0, new(1, 0, 0));

        await TestWaitHelpers.WaitUntilAsync(() => view.Groups.Select(static g => g.Key).SequenceEqual([0, 1]));
        await Assert.That(view.Keys.ToArray()).IsEquivalentTo([0, 1], CollectionOrdering.Matching);
        await Assert.That(view.Select(static pair => pair.Key).ToArray()).IsEquivalentTo([0, 1], CollectionOrdering.Matching);
    }

    /// <summary>Removing the first member of a group moves the group behind groups that now occur earlier.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_RemovingTheFirstMember_MovesTheGroupBack()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 1, 0), new(1, 0, 0), new(TestData.TestValueTwo, 1, 0)]);
        using var view = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
        await TestWaitHelpers.WaitUntilAsync(() => view.Groups.Select(static g => g.Key).SequenceEqual([1, 0]));

        list.RemoveAt(0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Groups.Select(static g => g.Key).SequenceEqual([0, 1]));
        await Assert.That(view[1].Select(static r => r.Id).ToArray()).IsEquivalentTo([TestData.TestValueTwo], CollectionOrdering.Matching);
    }

    /// <summary>Grouping with an element selector holds the selected elements, keyed by the item, in the order of the query.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ElementSelector_GroupsTheProjectedElements()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 1, TestData.TestValueTwo), new(1, 0, 1), new(TestData.TestValueTwo, 1, 0)]);
        using var view = list.Live.OrderBy(static r => r.Rank).GroupBy(static r => r.Tag, static r => r.Id).ToView(Sequencer.Immediate, 0);

        await TestWaitHelpers.WaitUntilAsync(() => view.Groups.Select(static g => g.Key).SequenceEqual([1, 0]));
        await Assert.That(view[1].ToArray()).IsEquivalentTo([TestData.TestValueTwo, 0], CollectionOrdering.Matching);
        await Assert.That(view[0].ToArray()).IsEquivalentTo([1], CollectionOrdering.Matching);
    }

    /// <summary>Reading every dictionary member of a group view from other threads while the source changes never throws and never shows a torn group.</summary>
    /// <param name="sharded">Whether to use a sharded source.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConcurrentReads_DuringWrites_NeverThrow(bool sharded)
    {
        using var source = sharded ? (IReactiveSource<LiveQueryRow>)new QuaternaryList<LiveQueryRow>() : new ReactiveList<LiveQueryRow>();
        using var view = source.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
        using var start = new Barrier(Writers + 1);
        var writing = Writers;
        var failure = default(Exception);
        var reads = 0;

        var writers = new Task[Writers];
        for (var w = 0; w < writers.Length; w++)
        {
            var offset = w * ChangesPerWriter;
            writers[w] = Task.Run(() =>
            {
                _ = start.SignalAndWait(TimeSpan.FromSeconds(TestData.TestValueTen));
                for (var i = 0; i < ChangesPerWriter; i++)
                {
                    Change(source, new(offset + i, i % KeyCount, 0), i);
                }

                _ = Interlocked.Decrement(ref writing);
            });
        }

        var reader = Task.Run(() =>
        {
            _ = start.SignalAndWait(TimeSpan.FromSeconds(TestData.TestValueTen));
            try
            {
                while (Volatile.Read(ref writing) > 0 || Volatile.Read(ref reads) < 1)
                {
                    ReadEverything(view);
                    _ = Interlocked.Increment(ref reads);
                }
            }
            catch (Exception ex)
            {
                Volatile.Write(ref failure, ex);
            }
        });

        await Task.WhenAll(writers);
        await reader;

        await Assert.That(Volatile.Read(ref failure)).IsNull();
        await Assert.That(Volatile.Read(ref reads)).IsGreaterThan(0);
    }

    /// <summary>Adds an item, and removes an earlier one every other change so groups come and go.</summary>
    /// <param name="source">The source.</param>
    /// <param name="row">The item to add.</param>
    /// <param name="step">The step of the writer.</param>
    private static void Change(IReactiveSource<LiveQueryRow> source, LiveQueryRow row, int step)
    {
        if (source is QuaternaryList<LiveQueryRow> quaternary)
        {
            quaternary.Add(row);
            if (step % TestData.TestValueTwo != 0)
            {
                _ = quaternary.RemoveMany(r => r.Tag == step % KeyCount);
            }

            return;
        }

        var list = (ReactiveList<LiveQueryRow>)source;
        list.Add(row);
        if (step % TestData.TestValueTwo != 0)
        {
            _ = list.RemoveMany(r => r.Tag == step % KeyCount);
        }
    }

    /// <summary>Calls every dictionary member of a view and checks each result is consistent with itself.</summary>
    /// <param name="view">The view.</param>
    /// <exception cref="InvalidOperationException">Thrown when a result contradicts itself.</exception>
    private static void ReadEverything(LiveGroupView<int, LiveQueryRow> view)
    {
        var keys = view.Keys.ToArray();
        _ = view.Values.ToArray();
        var pairs = view.ToArray();
        _ = view.Count;
        for (var key = 0; key < KeyCount; key++)
        {
            if (view.TryGetValue(key, out var members))
            {
                foreach (var member in members)
                {
                    if (member.Tag != key)
                    {
                        throw new InvalidOperationException($"A group of {key} held an item of {member.Tag}.");
                    }
                }
            }

            _ = view.ContainsKey(key);
        }

        if (keys.Length != new HashSet<int>(keys).Count || pairs.Length != new HashSet<int>(pairs.Select(static p => p.Key)).Count)
        {
            throw new InvalidOperationException("A snapshot repeated a group.");
        }
    }
}
