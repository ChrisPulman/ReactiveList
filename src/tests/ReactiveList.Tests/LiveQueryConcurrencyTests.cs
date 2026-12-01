// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveList.Tests;

/// <summary>Checks that queries stay correct while writers mutate the source, and that disposal is safe at any moment.</summary>
public class LiveQueryConcurrencyTests
{
    /// <summary>The number of writer tasks.</summary>
    private const int Writers = 3;

    /// <summary>The number of mutations each writer makes.</summary>
    private const int Rounds = 600;

    /// <summary>The number of writes that must have completed before a dispose, so the writers are provably running.</summary>
    private const int MinimumWritesBeforeDispose = 50;

    /// <summary>The number of identities each writer owns.</summary>
    private const int IdSpace = 10_000;

    /// <summary>Enumeration keeps a stable snapshot even when the view applies another write.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Enumerate_WhileItemsAreAdded_KeepsTheCapturedContents()
    {
        using ReactiveList<int> list = [1];
        using var view = list.Live.OrderBy(static item => item).ToView(Sequencer.Immediate);
        using var snapshot = view.GetEnumerator();
        list.Add(TestData.TestValueTwo);
        await TestWaitHelpers.WaitUntilAsync(() => view.Count == TestData.TestValueTwo);

        await Assert.That(snapshot.MoveNext()).IsTrue();
        await Assert.That(snapshot.Current).IsEqualTo(1);
        await Assert.That(snapshot.MoveNext()).IsFalse();
    }

    /// <summary>A view created during delivery never reapplies the mutation its initial snapshot already contains.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedViewCreatedDuringDelivery_DoesNotReplayItsSnapshot()
    {
        using var list = new ReactiveList<int>();
        LiveView<int>? view = null;

        list.CollectionChanged += (_, _) =>
        {
            if (view is not null)
            {
                return;
            }

            view = list.Live.OrderBy(static item => item).ToView(Sequencer.Immediate, 0);
            list.Add(TestData.TestValueTwo);
        };

        list.Add(1);

        using var result = view!;
        await Assert.That(result.ToArray()).IsEquivalentTo([1, TestData.TestValueTwo]);
    }

    /// <summary>Queries created while writers run on an ordered list converge to the LINQ result.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OrderedList_QueriesCreatedDuringWritesConverge()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        List<LiveView<LiveQueryRow>> views = [];
        var writers = StartWriters(list.Add, item => list.Remove(item));

        foreach (var query in LiveQueryCases.Rows)
        {
            views.Add(query.Build(list.Live));
            await Task.Yield();
        }

        await Task.WhenAll(writers);
        for (var i = 0; i < views.Count; i++)
        {
            await LiveQueryModelCheck.AssertConvergedAsync(views[i], LiveQueryCases.Rows[i], list.ToArray, true, []);
            views[i].Dispose();
        }
    }

    /// <summary>Queries created while writers run on a sharded list converge to the LINQ result.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_QueriesCreatedDuringWritesConverge()
    {
        using var list = new QuaternaryList<LiveQueryRow>();
        List<LiveView<LiveQueryRow>> views = [];
        var writers = StartWriters(list.Add, item => list.Remove(item));

        foreach (var query in LiveQueryCases.Rows)
        {
            views.Add(query.Build(list.Live));
            await Task.Yield();
        }

        await Task.WhenAll(writers);
        for (var i = 0; i < views.Count; i++)
        {
            await LiveQueryModelCheck.AssertConvergedAsync(views[i], LiveQueryCases.Rows[i], list.ToArray, false, []);
            views[i].Dispose();
        }
    }

    /// <summary>State streams created while writers run end on the LINQ answer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StateStreamsCreatedDuringWritesConverge()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        using var quaternary = new QuaternaryList<LiveQueryRow>();
        var writers = StartWriters(
            item =>
            {
                list.Add(item);
                quaternary.Add(item);
            },
            item =>
            {
                _ = list.Remove(item);
                _ = quaternary.Remove(item);
            });
        var listCount = new LiveQueryRecorder<int>();
        var quaternaryCount = new LiveQueryRecorder<int>();
        var quaternaryAny = new LiveQueryRecorder<bool>();
        await Task.Yield();
        using var first = list.Live.Where(static r => r.Tag != 0).Count().Subscribe(listCount);
        using var second = quaternary.Live.Where(static r => r.Tag != 0).Count().Subscribe(quaternaryCount);
        using var third = quaternary.Live.Any().Subscribe(quaternaryAny);

        await Task.WhenAll(writers);

        AssertSequenceIsValid(listCount.Values, Writers * Rounds);
        AssertSequenceIsValid(quaternaryCount.Values, Writers * Rounds);
        await TestWaitHelpers.WaitUntilAsync(() => listCount.Last == list.ToArray().Count(static r => r.Tag != 0));
        await TestWaitHelpers.WaitUntilAsync(() => quaternaryCount.Last == quaternary.ToArray().Count(static r => r.Tag != 0));
        await TestWaitHelpers.WaitUntilAsync(() => quaternaryAny.Last == (quaternary.Count > 0));
    }

    /// <summary>Disposing views and subscriptions while writers run is safe and leaves no active item subscriptions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisposeDuringMutationStorm_IsSafe()
    {
        using var list = new ReactiveList<LiveQueryRow>();
        using var quaternary = new QuaternaryList<LiveQueryRow>();
        var listCounter = new LiveQuerySubscriptionCounter();
        var quaternaryCounter = new LiveQuerySubscriptionCounter();
        List<IDisposable> disposables = [];
        foreach (var query in LiveQueryCases.Rows)
        {
            disposables.Add(query.Build(list.Live));
            disposables.Add(query.Build(quaternary.Live));
        }

        disposables.Add(list.Live.SelectMany(listCounter.Observe).Subscribe(new LiveQueryRecorder<int>()));
        disposables.Add(quaternary.Live.SelectMany(quaternaryCounter.Observe).Subscribe(new LiveQueryRecorder<int>()));
        disposables.Add(list.Live.Count().Subscribe(new LiveQueryRecorder<int>()));
        disposables.Add(quaternary.Live.Count().Subscribe(new LiveQueryRecorder<int>()));
        var writes = new int[1];
        var writers = StartWriters(
            item =>
            {
                list.Add(item);
                quaternary.Add(item);
                _ = Interlocked.Increment(ref writes[0]);
            },
            item =>
            {
                _ = list.Remove(item);
                _ = quaternary.Remove(item);
            });
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref writes[0]) >= MinimumWritesBeforeDispose);

        var disposer = Task.Run(() =>
        {
            foreach (var disposable in disposables)
            {
                disposable.Dispose();
                disposable.Dispose();
            }
        });

        await Task.WhenAll([.. writers, disposer]);

        await TestWaitHelpers.WaitUntilAsync(() => listCounter.Active == 0 && quaternaryCounter.Active == 0);
    }

    /// <summary>Disposing the source while writers still run completes every stream and does not throw.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceDisposedDuringWrites_CompletesStreams()
    {
        var list = new ReactiveList<LiveQueryRow>();
        var count = new LiveQueryRecorder<int>();
        using var subscription = list.Live.Count().Subscribe(count);
        using var view = list.Live.OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0);
        var writes = 0;
        var writer = Task.Run(() =>
        {
            for (var i = 0; i < Rounds; i++)
            {
                try
                {
                    list.Add(new(i, 0, 0));
                    _ = Interlocked.Increment(ref writes);
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        });
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref writes) >= MinimumWritesBeforeDispose);

        list.Dispose();
        await writer;

        await TestWaitHelpers.WaitUntilAsync(() => count.Completed);
    }

    /// <summary>Disposing a view, a state stream subscription and a merge twice is safe.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DoubleDispose_IsSafe()
    {
        using var list = new ReactiveList<LiveQueryRow>([new(0, 0, 0)]);
        var view = list.Live.OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0);
        var plain = list.Live.ToView(Sequencer.Immediate, 0);
        var groups = list.Live.GroupBy(static r => r.Tag).ToView(Sequencer.Immediate, 0);
        var count = list.Live.Count().Subscribe(new LiveQueryRecorder<int>());
        var merge = list.Live.SelectMany(static r => new Signal<int>()).Subscribe(new LiveQueryRecorder<int>());

        var act = () =>
        {
            for (var i = 0; i < TestData.TestValueTwo; i++)
            {
                view.Dispose();
                plain.Dispose();
                groups.Dispose();
                count.Dispose();
                merge.Dispose();
            }
        };

        await Assert.That(act).ThrowsNothing();
    }

    /// <summary>Checks that every count a state stream published is a possible count and that no value repeats the one before it.</summary>
    /// <param name="values">The published counts, in order.</param>
    /// <param name="maximum">The most items that can ever match.</param>
    /// <exception cref="InvalidOperationException">Thrown when a count is out of range or repeats.</exception>
    private static void AssertSequenceIsValid(int[] values, int maximum)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] < 0 || values[i] > maximum)
            {
                throw new InvalidOperationException($"The count {values[i]} at position {i} is outside 0..{maximum}.");
            }

            if (i > 0 && values[i] == values[i - 1])
            {
                throw new InvalidOperationException($"The count {values[i]} repeats at position {i}.");
            }
        }
    }

    /// <summary>Starts writers that add and remove items they own.</summary>
    /// <param name="add">Adds an item to the source.</param>
    /// <param name="remove">Removes an item from the source.</param>
    /// <returns>The writer tasks.</returns>
    private static Task[] StartWriters(Action<LiveQueryRow> add, Action<LiveQueryRow> remove)
    {
        var tasks = new Task[Writers];
        for (var writer = 0; writer < Writers; writer++)
        {
            var offset = writer * IdSpace;
            tasks[writer] = Task.Run(() =>
            {
                List<LiveQueryRow> owned = [];
                for (var i = 0; i < Rounds; i++)
                {
                    if (owned.Count > 0 && RandomNumberGenerator.GetInt32(TestData.TestValueThree) == 0)
                    {
                        var index = RandomNumberGenerator.GetInt32(owned.Count);
                        remove(owned[index]);
                        owned.RemoveAt(index);
                        continue;
                    }

                    var row = new LiveQueryRow(offset + i, RandomNumberGenerator.GetInt32(TestData.TestValueFour), RandomNumberGenerator.GetInt32(TestData.TestValueThree));
                    owned.Add(row);
                    add(row);
                }
            });
        }

        return tasks;
    }
}
