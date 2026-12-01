// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Linearizability and multi-thread stress tests for <see cref="ReactiveList{T}"/>.</summary>
public class ReactiveListConcurrencyFuzzTests
{
    /// <summary>The number of random operation schedules checked for linearizability.</summary>
    private const int LinearizabilityIterations = 150;

    /// <summary>The number of threads CsCheck uses to run schedules.</summary>
    private const int LinearizabilityThreads = 4;

    /// <summary>The largest item value used by the linearizability operations.</summary>
    private const int MaxValue = 5;

    /// <summary>The largest divisor used by the removal predicate.</summary>
    private const int MaxDivisor = 3;

    /// <summary>The number of writer tasks in the stress tests.</summary>
    private const int Writers = 4;

    /// <summary>The number of reader tasks in the stress tests.</summary>
    private const int Readers = 3;

    /// <summary>The number of operations each writer performs.</summary>
    private const int WriterOperations = 4000;

    /// <summary>The number of distinct item values in the stress tests.</summary>
    private const int ValueCount = 9;

    /// <summary>The number of reads each reader performs.</summary>
    private const int ReaderOperations = 1500;

    /// <summary>The timeout, in milliseconds, for waits that must not deadlock.</summary>
    private const int DeadlockTimeoutMilliseconds = 5000;

    /// <summary>The number of disposing tasks in the dispose race test.</summary>
    private const int Disposers = 4;

    /// <summary>The number of operations per writer in the notification-order test.</summary>
    private const int OrderedOperations = 600;

    /// <summary>The offset that separates the values written by different writers.</summary>
    private const int WriterValueStride = 100_000;

    /// <summary>The first sample item.</summary>
    private const int First = 1;

    /// <summary>The second sample item and the pair size.</summary>
    private const int Second = 2;

    /// <summary>The third sample item.</summary>
    private const int Third = 3;

    /// <summary>The mutations that keep every value's multiplicity even.</summary>
    private static readonly Action<ReactiveList<string>, string>[] PairOperations =
    [
        static (list, value) => list.AddRange([value, value]),
        static (list, value) => list.RemoveMany(item => item == value),
        static (list, value) => list.InsertRange(0, [value, value]),
        static (list, value) => list.Edit(editable =>
        {
            editable.Add(value);
            editable.Add(value);
        }),
        static (list, value) => list.ReplaceAll([value, value, value, value]),
        static (list, value) => list.Remove([value, value]),
        static (list, _) => list.Clear(),
    ];

    /// <summary>Checks that parallel mutations always match some sequential ordering of the same operations.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task Parallel_Mutations_AreLinearizable()
    {
        var value = Gen.Int[0, MaxValue];
        var values = value.Array[0, MaxValue];
        Gen.Const(static () => (new ReactiveList<int>(), (List<int>)[])).SampleParallel(
            value.Operation<ReactiveList<int>, List<int>>(
                static v => $"Add({v})",
                static (list, v) => list.Add(v),
                static (model, v) => model.Add(v)),
            value.Operation<ReactiveList<int>, List<int>>(
                static v => $"Insert(0, {v})",
                static (list, v) => list.Insert(0, v),
                static (model, v) => model.Insert(0, v)),
            value.Operation<ReactiveList<int>, List<int>>(
                static v => $"Remove({v})",
                static (list, v) => list.Remove(v),
                static (model, v) => model.Remove(v)),
            Gen.Int[1, MaxDivisor].Operation<ReactiveList<int>, List<int>>(
                static k => $"RemoveMany(v % {k} == 0)",
                static (list, k) => list.RemoveMany(v => v % k == 0),
                static (model, k) => model.RemoveAll(v => v % k == 0)),
            values.Operation<ReactiveList<int>, List<int>>(
                static a => $"AddRange([{string.Join(",", a)}])",
                static (list, a) => list.AddRange(a),
                static (model, a) => model.AddRange(a)),
            values.Operation<ReactiveList<int>, List<int>>(
                static a => $"ReplaceAll([{string.Join(",", a)}])",
                static (list, a) => list.ReplaceAll(a),
                ReplaceAll),
            equal: static (list, model) => list.ToArray().AsSpan().SequenceEqual(model.ToArray()) && list.Count == model.Count,
            iter: LinearizabilityIterations,
            threads: LinearizabilityThreads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that readers never see torn state while writers apply atomic pair operations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stress_ReadersNeverObserveTornState()
    {
        using var list = new ReactiveList<string>();
        var failures = new ConcurrentQueue<string>();
        var tasks = new List<Task>();
        for (var writer = 0; writer < Writers; writer++)
        {
            tasks.Add(Task.Run(() => RunWriter(list, failures)));
        }

        for (var reader = 0; reader < Readers; reader++)
        {
            tasks.Add(Task.Run(() => RunReader(list, failures)));
        }

        await Task.WhenAll(tasks);

        await Assert.That(failures).IsEmpty();
        await Assert.That(HasEvenMultiplicities(list.ToArray())).IsTrue();
    }

    /// <summary>Checks that the stream replays, in order and without overlap, to the final list under concurrent writers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stress_StreamAndCollectionChanged_ReplayToFinalState()
    {
        using var list = new ReactiveList<int>();
        var streamShadow = new List<int>();
        var collectionShadow = new List<int>();
        var overlaps = 0;
        var active = 0;
        using var subscription = list.Stream.Subscribe(notification =>
        {
            if (Interlocked.Increment(ref active) != 1)
            {
                _ = Interlocked.Increment(ref overlaps);
            }

            ReplayStream(streamShadow, notification);
            _ = Interlocked.Decrement(ref active);
        });
        list.CollectionChanged += (_, args) => ReplayCollection(collectionShadow, args, list.ToArray);

        var tasks = new List<Task>();
        for (var writer = 0; writer < Writers; writer++)
        {
            var offset = writer * WriterValueStride;
            tasks.Add(Task.Run(() => RunOrderedWriter(list, offset)));
        }

        await Task.WhenAll(tasks);

        var expected = list.ToArray();
        await Assert.That(overlaps).IsEqualTo(0);
        await Assert.That(streamShadow.ToArray()).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(collectionShadow.ToArray()).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Checks that concurrent disposal completes the stream exactly once and never throws anything but disposal errors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_Concurrent_CompletesOnceWithoutUnexpectedErrors()
    {
        var list = new ReactiveList<int>([First, Second, Third]);
        var completions = 0;
        var unexpected = new ConcurrentQueue<Exception>();
        using var subscription = list.Stream.Subscribe(static _ => { }, static _ => { }, () => Interlocked.Increment(ref completions));

        var tasks = new List<Task>();
        for (var disposer = 0; disposer < Disposers; disposer++)
        {
            tasks.Add(Task.Run(list.Dispose));
        }

        for (var writer = 0; writer < Writers; writer++)
        {
            tasks.Add(Task.Run(() => AddUntilDisposed(list, unexpected)));
        }

        await Task.WhenAll(tasks);

        await Assert.That(unexpected).IsEmpty();
        await Assert.That(Volatile.Read(ref completions)).IsEqualTo(1);
        await Assert.That(list.IsDisposed).IsTrue();
    }

    /// <summary>Checks that a handler can mutate the list and that its changes are delivered after the current notification.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reentrancy_HandlerMutatingList_DeliversInOrderWithoutDeadlock()
    {
        using var list = new ReactiveList<int>();
        var seen = new List<int>();
        using var subscription = list.Stream.Subscribe(notification =>
        {
            seen.Add(notification.Item);
            if (notification.Item == 1)
            {
                list.Add(Second);
            }
        });

        list.Add(1);

        await Assert.That(seen.ToArray()).IsEquivalentTo([First, Second], CollectionOrdering.Matching);
        await Assert.That(list.ToArray()).IsEquivalentTo([First, Second], CollectionOrdering.Matching);
    }

    /// <summary>Checks that a handler waiting for another thread's mutation does not deadlock that thread.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CrossThread_HandlerWaitingForAnotherWriter_DoesNotDeadlock()
    {
        using var list = new ReactiveList<int>();
        using var otherDone = new ManualResetEventSlim();
        var waitResult = false;
        using var subscription = list.Stream.Subscribe(notification =>
        {
            if (notification.Item != 1)
            {
                return;
            }

            var other = Task.Run(() =>
            {
                list.Add(Second);
                otherDone.Set();
            });
            waitResult = otherDone.Wait(DeadlockTimeoutMilliseconds);
            GC.KeepAlive(other);
        });

        list.Add(1);

        await Assert.That(waitResult).IsTrue();
        await Assert.That(list.ToArray()).IsEquivalentTo([First, Second], CollectionOrdering.Matching);
    }

    /// <summary>Checks that an exception thrown by a handler leaves the list consistent and later notifications flowing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HandlerException_LeavesListConsistentAndNotificationsFlowing()
    {
        using var list = new ReactiveList<int>();
        var received = new List<int>();
        var throwOnce = true;
        list.CollectionChanged += (_, _) =>
        {
            if (!throwOnce)
            {
                return;
            }

            throwOnce = false;
            throw new InvalidOperationException("handler failure");
        };
        using var subscription = list.Stream.Subscribe(notification => received.Add(notification.Item));

        Action first = () => list.Add(1);
        await Assert.That(first).Throws<InvalidOperationException>();
        list.Add(Second);

        await Assert.That(list.ToArray()).IsEquivalentTo([First, Second], CollectionOrdering.Matching);
        await Assert.That(received.ToArray()).IsEquivalentTo([First, Second], CollectionOrdering.Matching);
    }

    /// <summary>Checks that mutating the list from inside its own edit action is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_ReentrantMutation_IsRejected()
    {
        using var list = new ReactiveList<int>([1]);

        Action edit = () => list.Edit(_ => list.Add(Second));

        await Assert.That(edit).Throws<InvalidOperationException>();
        await Assert.That(list.ToArray()).IsEquivalentTo([1], CollectionOrdering.Matching);
    }

    /// <summary>Replaces the model contents.</summary>
    /// <param name="model">The model.</param>
    /// <param name="values">The new contents.</param>
    private static void ReplaceAll(List<int> model, int[] values)
    {
        model.Clear();
        model.AddRange(values);
    }

    /// <summary>Tests that every distinct value appears an even number of times.</summary>
    /// <param name="items">The items.</param>
    /// <returns><see langword="true"/> when all multiplicities are even.</returns>
    private static bool HasEvenMultiplicities(string[] items)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            counts[item] = counts.GetValueOrDefault(item) + 1;
        }

        return counts.Values.All(static count => count % Second == 0);
    }

    /// <summary>Copies the list through a single enumerator.</summary>
    /// <param name="list">The shared list.</param>
    /// <returns>The items one enumerator produced.</returns>
    private static string[] EnumerateOnce(ReactiveList<string> list)
    {
        // A spread or LINQ copy reads Count and then enumerates, which is two separate reads under concurrent writers.
        var items = new List<string>();
        foreach (var item in list)
        {
            items.Add(item);
        }

        return [.. items];
    }

    /// <summary>Applies pair-preserving mutations.</summary>
    /// <param name="list">The shared list.</param>
    /// <param name="failures">Receives unexpected failures.</param>
    private static void RunWriter(ReactiveList<string> list, ConcurrentQueue<string> failures)
    {
        try
        {
            for (var i = 0; i < WriterOperations; i++)
            {
                ApplyPairOperation(list);
            }
        }
        catch (Exception ex)
        {
            failures.Enqueue($"writer: {ex}");
        }
    }

    /// <summary>Applies one randomly chosen operation that keeps every value's multiplicity even.</summary>
    /// <param name="list">The shared list.</param>
    private static void ApplyPairOperation(ReactiveList<string> list)
    {
        var value = RandomNumberGenerator.GetInt32(1, ValueCount + 1).ToString();
        PairOperations[RandomNumberGenerator.GetInt32(PairOperations.Length)](list, value);
    }

    /// <summary>Reads the list through every unlocked-looking API and validates what it sees.</summary>
    /// <param name="list">The shared list.</param>
    /// <param name="failures">Receives unexpected failures.</param>
    private static void RunReader(ReactiveList<string> list, ConcurrentQueue<string> failures)
    {
        try
        {
            for (var i = 0; i < ReaderOperations; i++)
            {
                if (!HasEvenMultiplicities(list.ToArray()) || !HasEvenMultiplicities(EnumerateOnce(list)))
                {
                    failures.Enqueue("a snapshot had an odd multiplicity");
                }

                ReadByIndex(list, failures);
            }
        }
        catch (Exception ex)
        {
            failures.Enqueue($"reader: {ex}");
        }
    }

    /// <summary>Reads items through the count and indexer while writers run.</summary>
    /// <param name="list">The shared list.</param>
    /// <param name="failures">Receives unexpected failures.</param>
    private static void ReadByIndex(ReactiveList<string> list, ConcurrentQueue<string> failures)
    {
        var count = list.Count;
        for (var index = 0; index < count; index++)
        {
            try
            {
                if (list[index] is null)
                {
                    failures.Enqueue("indexer returned null for a list that never holds null");
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                // The list legitimately shrank between reading Count and reading the item.
                return;
            }
        }
    }

    /// <summary>Adds and inserts distinct values and removes some of them again.</summary>
    /// <param name="list">The shared list.</param>
    /// <param name="offset">The first value this writer uses.</param>
    private static void RunOrderedWriter(ReactiveList<int> list, int offset)
    {
        for (var i = 0; i < OrderedOperations; i++)
        {
            var value = offset + i;
            if (i % MaxDivisor == 0)
            {
                list.Insert(0, value);
            }
            else
            {
                list.Add(value);
            }

            if (i % ValueCount == 0)
            {
                _ = list.Remove(value);
            }
        }
    }

    /// <summary>Adds items until the list is disposed.</summary>
    /// <param name="list">The shared list.</param>
    /// <param name="unexpected">Receives unexpected exceptions.</param>
    private static void AddUntilDisposed(ReactiveList<int> list, ConcurrentQueue<Exception> unexpected)
    {
        try
        {
            for (var i = 0; i < WriterOperations; i++)
            {
                list.Add(i);
            }
        }
        catch (ObjectDisposedException)
        {
            // Mutating a disposed list is the documented outcome.
        }
        catch (Exception ex)
        {
            unexpected.Enqueue(ex);
        }
    }

    /// <summary>Replays a stream notification onto a shadow list.</summary>
    /// <param name="shadow">The shadow list.</param>
    /// <param name="notification">The notification.</param>
    private static void ReplayStream(List<int> shadow, CacheNotify<int> notification)
    {
        switch (notification.Action)
        {
            case CacheAction.Added:
            {
                shadow.Insert(notification.CurrentIndex, notification.Item);
                break;
            }

            case CacheAction.Removed:
            {
                shadow.RemoveAt(notification.CurrentIndex);
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Replays a collection-changed notification onto a shadow list.</summary>
    /// <param name="shadow">The shadow list.</param>
    /// <param name="args">The notification arguments.</param>
    /// <param name="resync">Reads the authoritative contents for a reset.</param>
    private static void ReplayCollection(List<int> shadow, NotifyCollectionChangedEventArgs args, Func<int[]> resync)
    {
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Add:
            {
                shadow.Insert(args.NewStartingIndex, (int)args.NewItems![0]!);
                break;
            }

            case NotifyCollectionChangedAction.Remove:
            {
                shadow.RemoveAt(args.OldStartingIndex);
                break;
            }

            default:
            {
                shadow.Clear();
                shadow.AddRange(resync());
                break;
            }
        }
    }
}
