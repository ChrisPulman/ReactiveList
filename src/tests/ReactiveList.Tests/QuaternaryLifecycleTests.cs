// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies disposal, notification delivery, enumeration, and argument handling of the quaternary collections.</summary>
public sealed class QuaternaryLifecycleTests
{
    /// <summary>The first sample value.</summary>
    private const int First = 1;

    /// <summary>The second sample value.</summary>
    private const int Second = 2;

    /// <summary>The third sample value.</summary>
    private const int Third = 3;

    /// <summary>The number of items in a small sample collection.</summary>
    private const int SampleCount = 5;

    /// <summary>The number of items in a larger sample collection.</summary>
    private const int LargeSampleCount = 100;

    /// <summary>A value that no sample collection holds.</summary>
    private const int MissingValue = 999;

    /// <summary>The offset added to values that a callback inserts.</summary>
    private const int InsertedOffset = 100;

    /// <summary>The number of threads used by concurrent tests.</summary>
    private const int ThreadCount = 8;

    /// <summary>The number of handlers each thread adds.</summary>
    private const int HandlersPerThread = 50;

    /// <summary>The number of subscribe and dispose cycles per thread.</summary>
    private const int SubscribeCycles = 500;

    /// <summary>The number of notifications queued before disposal.</summary>
    private const int QueuedNotifications = 200;

    /// <summary>The number of rounds of the dispose while running test.</summary>
    private const int DisposeRounds = 10;

    /// <summary>The number of worker threads in the dispose while running test.</summary>
    private const int DisposeWorkers = 4;

    /// <summary>The number of loop iterations per worker in the dispose while running test.</summary>
    private const int DisposeIterations = 20_000;

    /// <summary>The spacing between the item ranges of different workers.</summary>
    private const int WorkerSpacing = 100_000;

    /// <summary>How often a worker does a heavier operation.</summary>
    private const int HeavyEvery = 50;

    /// <summary>The number of values in the remove by predicate sample.</summary>
    private const int PredicateSample = 30;

    /// <summary>The modulus of the sample indexes.</summary>
    private const int IndexModulus = 3;

    /// <summary>The iteration count of the allocation test warm-up.</summary>
    private const int WarmupIterations = 256;

    /// <summary>The iteration count of the measured allocation test.</summary>
    private const int MeasuredIterations = 1024;

    /// <summary>The number of keys cycled by the allocation test.</summary>
    private const int AllocationKeys = 64;

    /// <summary>The key offset for values the allocation test adds and removes.</summary>
    private const int AllocationOffset = 1000;

    /// <summary>The value that makes the predicate test throw.</summary>
    private const int ThrowingValue = 20;

    /// <summary>The name of the sample index.</summary>
    private const string IndexName = "index";

    /// <summary>The property name raised for the count.</summary>
    private const string CountName = "Count";

    /// <summary>The property name raised for the indexer.</summary>
    private const string ItemName = "Item[]";

    /// <summary>The maximum time a possibly blocking operation may take before the test fails.</summary>
    private static readonly TimeSpan BlockingTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Verifies that concurrent Dispose calls complete the stream exactly once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_ConcurrentCalls_CompleteStreamOnce()
    {
        var list = new QuaternaryList<int>();
        var completions = 0;
        using var subscription = list.Stream.Subscribe(static notification => { }, () => Interlocked.Increment(ref completions));

        var disposers = new Task[ThreadCount];
        for (var i = 0; i < disposers.Length; i++)
        {
            disposers[i] = Task.Run(list.Dispose);
        }

        await Task.WhenAll(disposers).WaitAsync(BlockingTimeout);
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref completions) >= 1);

        await Assert.That(list.IsDisposed).IsTrue();
        await Assert.That(Volatile.Read(ref completions)).IsEqualTo(1);
    }

    /// <summary>Verifies that every list operation throws <see cref="ObjectDisposedException"/> after disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_AfterDispose_OperationsThrowObjectDisposed()
    {
        var list = new QuaternaryList<int> { First };
        list.Dispose();

        Action[] operations =
        [
            () => list.Add(Second),
            () => _ = list.Remove(First),
            () => _ = list.Contains(First),
            () => list.AddRange([First, Second]),
            () => list.RemoveRange([First]),
            () => _ = list.RemoveMany(static value => true),
            () => list.Edit(static collection => { }),
            () => list.ReplaceAll([First]),
            () => list.Clear(),
            () => list.AddIndex(IndexName, static value => value),
            () => _ = list[0],
            () => _ = list.ToArray(),
            () => _ = list.Snapshot(),
            () => _ = list.GetEnumerator(),
            () => list.CopyTo(new int[SampleCount], 0),
            () => _ = list.GetItemsBySecondaryIndex(IndexName, First),
        ];

        foreach (var operation in operations)
        {
            await Assert.That(operation).Throws<ObjectDisposedException>();
        }

        await Assert.That(list.IsDisposed).IsTrue();
    }

    /// <summary>Verifies that every dictionary operation throws <see cref="ObjectDisposedException"/> after disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_AfterDispose_OperationsThrowObjectDisposed()
    {
        var dictionary = new QuaternaryDictionary<int, int>();
        dictionary[First] = First;
        dictionary.Dispose();

        Action[] operations =
        [
            () => dictionary.Add(Second, Second),
            () => _ = dictionary.TryAdd(Second, Second),
            () => dictionary.AddOrUpdate(First, Second),
            () => _ = dictionary.Remove(First),
            () => _ = dictionary.TryGetValue(First, out _),
            () => _ = dictionary.ContainsKey(First),
            () => dictionary.AddRange([new(Third, Third)]),
            () => dictionary.RemoveKeys([First]),
            () => _ = dictionary.RemoveMany(static pair => true),
            () => dictionary.Edit(static target => { }),
            () => dictionary.Clear(),
            () => dictionary.AddValueIndex(IndexName, static value => value),
            () => _ = dictionary.ToArray(),
            () => _ = dictionary.Keys,
            () => _ = dictionary.Values,
            () => _ = dictionary.GetEnumerator(),
            () => dictionary.CopyTo(new KeyValuePair<int, int>[SampleCount], 0),
        ];

        foreach (var operation in operations)
        {
            await Assert.That(operation).Throws<ObjectDisposedException>();
        }
    }

    /// <summary>Checks that disposal completes a stream whose first subscriber starts concurrently.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stream_FirstSubscribeRacesSourceDisposal_Completes()
    {
        const int rounds = 128;
        await Parallel.ForAsync(0, rounds, static async (_, cancellationToken) =>
        {
            var source = new QuaternaryList<int>();
            var observer = new LiveQueryRecorder<CacheNotify<int>>();
            var subscribe = Task.Run(() => source.Stream.Subscribe(observer), cancellationToken);
            var dispose = Task.Run(source.Dispose, cancellationToken);
            using var subscription = await subscribe;
            await dispose;
            await TestWaitHelpers.WaitUntilAsync(() => observer.Completed || observer.Error is not null);
            await Assert.That(observer.Error).IsNull();
        });
    }

    /// <summary>Verifies that Count, Version, and Dispose stay usable after disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AfterDispose_CountVersionAndDispose_DoNotThrow()
    {
        var list = new QuaternaryList<int> { First, Second };
        list.Dispose();
        list.Dispose();

        await Assert.That(list.Count).IsEqualTo(Second);
        await Assert.That(list.Version).IsGreaterThan(0L);
    }

    /// <summary>Verifies that subscribing to a disposed collection completes immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stream_SubscribeAfterDispose_Completes()
    {
        var list = new QuaternaryList<int>();
        list.Dispose();
        var completed = false;
        using var subscription = list.Stream.Subscribe(static notification => { }, () => completed = true);

        await Assert.That(completed).IsTrue();
    }

    /// <summary>Verifies that queued notifications are delivered before the stream completes on disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_DeliversQueuedNotificationsBeforeCompletion()
    {
        var list = new QuaternaryList<int>();
        var received = 0;
        var completed = 0;
        var receivedAfterCompleted = 0;
        using var subscription = list.Stream.Subscribe(
            notification =>
            {
                if (Volatile.Read(ref completed) != 0)
                {
                    _ = Interlocked.Increment(ref receivedAfterCompleted);
                }

                _ = Interlocked.Increment(ref received);
            },
            () => Volatile.Write(ref completed, 1));

        for (var i = 0; i < QueuedNotifications; i++)
        {
            list.Add(i);
        }

        list.Dispose();
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref completed) == 1);

        await Assert.That(Volatile.Read(ref received)).IsEqualTo(QueuedNotifications);
        await Assert.That(Volatile.Read(ref receivedAfterCompleted)).IsEqualTo(0);
    }

    /// <summary>Verifies that disposing while workers run only produces <see cref="ObjectDisposedException"/>.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_WhileWorkersRun_OnlyThrowsObjectDisposed()
    {
        for (var round = 0; round < DisposeRounds; round++)
        {
            var list = new QuaternaryList<int>();
            list.AddIndex(IndexName, static i => i % IndexModulus);
            var unexpected = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
            using var subscription = list.Stream.Subscribe(static notification => { });

            var workers = new Task[DisposeWorkers];
            for (var worker = 0; worker < workers.Length; worker++)
            {
                var offset = worker * WorkerSpacing;
                workers[worker] = Task.Run(() => HammerUntilDisposed(list, offset, unexpected));
            }

            await TestWaitHelpers.WaitUntilAsync(() => list.Count > 0);
            list.Dispose();
            await Task.WhenAll(workers).WaitAsync(BlockingTimeout);

            await Assert.That(unexpected.ToArray()).IsEmpty();
        }
    }

    /// <summary>Verifies that an observer that throws does not stop notifications to other observers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stream_ThrowingObserver_DoesNotStopOtherObservers()
    {
        using var list = new QuaternaryList<int>();
        var received = 0;
        var errors = 0;
        using var faulty = list.Stream.Subscribe(
            static notification => throw new InvalidOperationException("observer failure"),
            error => Interlocked.Increment(ref errors));
        using var healthy = list.Stream.Subscribe(notification => Interlocked.Increment(ref received));

        list.Add(First);
        list.Add(Second);
        list.Add(Third);

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref received) == Third);
        await Assert.That(Volatile.Read(ref errors)).IsEqualTo(1);
    }

    /// <summary>Verifies that a throwing CollectionChanged handler does not stop later notifications.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CollectionChanged_ThrowingHandler_DoesNotStopLaterNotifications()
    {
        using var list = new QuaternaryList<int>();
        var calls = 0;
        list.CollectionChanged += (sender, args) =>
        {
            _ = Interlocked.Increment(ref calls);
            throw new InvalidOperationException("handler failure");
        };

        list.Add(First);
        list.Add(Second);
        list.Add(Third);

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref calls) == Third);
    }

    /// <summary>Verifies that handlers subscribed from many threads are all kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CollectionChanged_ConcurrentSubscribe_KeepsEveryHandler()
    {
        using var list = new QuaternaryList<int>();
        var calls = 0;
        var subscribers = new Task[ThreadCount];
        for (var t = 0; t < subscribers.Length; t++)
        {
            subscribers[t] = Task.Run(() =>
            {
                for (var i = 0; i < HandlersPerThread; i++)
                {
                    list.CollectionChanged += (sender, args) => Interlocked.Increment(ref calls);
                }
            });
        }

        await Task.WhenAll(subscribers).WaitAsync(BlockingTimeout);
        list.Add(First);

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref calls) == ThreadCount * HandlersPerThread);
    }

    /// <summary>Verifies that stream subscribe and unsubscribe from many threads leaves no phantom observer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stream_ConcurrentSubscribeAndDispose_LeavesNoObservers()
    {
        using var list = new QuaternaryList<int>();
        var workers = new Task[ThreadCount];
        for (var w = 0; w < workers.Length; w++)
        {
            workers[w] = Task.Run(async () =>
            {
                for (var i = 0; i < SubscribeCycles; i++)
                {
                    var subscription = list.Stream.Subscribe(static notification => { });
                    var other = Task.Run(subscription.Dispose);
                    subscription.Dispose();
                    await other.ConfigureAwait(false);
                }
            });
        }

        await Task.WhenAll(workers).WaitAsync(BlockingTimeout);

        var delivered = 0;
        using var late = list.Stream.Subscribe(_ => Interlocked.Increment(ref delivered));
        list.Add(First);

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref delivered) == 1);
    }

    /// <summary>Verifies that enumerating while adding to the same list neither throws nor loops forever.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Enumeration_WithReentrantAdd_UsesSnapshot()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Enumerable.Range(0, SampleCount));
        var seen = 0;
        foreach (var item in list)
        {
            list.Add(item + InsertedOffset);
            seen++;
        }

        await Assert.That(seen).IsEqualTo(SampleCount);
        await Assert.That(list.Count).IsEqualTo(SampleCount + SampleCount);
    }

    /// <summary>Verifies that an abandoned enumerator does not block writers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Enumeration_Abandoned_DoesNotBlockWriters()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Enumerable.Range(0, SampleCount));
        var enumerator = list.GetEnumerator();
        _ = enumerator.MoveNext();

        await Task.Run(() => list.Add(MissingValue)).WaitAsync(BlockingTimeout);
        await Task.Run(list.Clear).WaitAsync(BlockingTimeout);

        await Assert.That(list.Count).IsEqualTo(0);
    }

    /// <summary>Verifies that dictionary enumeration with a reentrant write uses a snapshot.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryEnumeration_WithReentrantWrite_UsesSnapshot()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        foreach (var i in Enumerable.Range(0, SampleCount))
        {
            dictionary[i] = i;
        }

        var seen = 0;
        foreach (var pair in dictionary)
        {
            dictionary[pair.Key + InsertedOffset] = pair.Value;
            seen++;
        }

        await Assert.That(seen).IsEqualTo(SampleCount);
        await Assert.That(dictionary.Count).IsEqualTo(SampleCount + SampleCount);
    }

    /// <summary>Verifies that a RemoveMany predicate may call back into the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveMany_PredicateReadingTheList_DoesNotThrowOrDeadlock()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Enumerable.Range(0, LargeSampleCount));

        var removed = await Task.Run(() => list.RemoveMany(i => list.Contains(i) && i % Second == 0)).WaitAsync(BlockingTimeout);

        await Assert.That(removed).IsEqualTo(LargeSampleCount / Second);
        await Assert.That(list.Count).IsEqualTo(LargeSampleCount / Second);
    }

    /// <summary>Verifies that a failing RemoveMany predicate leaves the list unchanged and consistent.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemoveMany_ThrowingPredicate_LeavesListConsistent()
    {
        using var list = new QuaternaryList<int>();
        list.AddIndex(IndexName, static i => i % IndexModulus);
        list.AddRange(Enumerable.Range(0, PredicateSample));

        await Assert.That(() => list.RemoveMany(static i => i == ThrowingValue ? throw new InvalidOperationException() : i % Second == 0))
            .Throws<InvalidOperationException>();

        await Assert.That(list.Count).IsEqualTo(list.ToArray().Length);
        for (var key = 0; key < IndexModulus; key++)
        {
            await Assert.That(list.GetItemsBySecondaryIndex(IndexName, key).Count()).IsEqualTo(list.ToArray().Count(i => i % IndexModulus == key));
        }
    }

    /// <summary>Verifies that a failing Edit action keeps Count and the indexes consistent with the partial edit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Edit_ThrowingAction_KeepsCountAndIndexesConsistent()
    {
        using var list = new QuaternaryList<int>();
        list.AddIndex(IndexName, static i => i % IndexModulus);
        list.Add(First);

        await Assert.That(() => list.Edit(static collection =>
        {
            collection.Add(Second);
            collection.Add(Third);
            throw new InvalidOperationException();
        })).Throws<InvalidOperationException>();

        await Assert.That(list.Count).IsEqualTo(Third);
        await Assert.That(list.GetItemsBySecondaryIndex(IndexName, Second).ToArray()).IsEquivalentTo([Second]);
        await Assert.That(list.Contains(Third)).IsTrue();
    }

    /// <summary>Verifies that PropertyChanged handlers run outside the collection locks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PropertyChanged_Handler_CanReenterTheCollection()
    {
        using var list = new QuaternaryList<int>();
        var failures = 0;
        list.PropertyChanged += (sender, args) =>
        {
            try
            {
                _ = list.Contains(First);
                _ = list.ToArray();
                _ = list.Snapshot();
            }
            catch (Exception)
            {
                _ = Interlocked.Increment(ref failures);
            }
        };

        list.Add(First);
        list.AddRange([Second, Third]);
        _ = list.Remove(First);
        list.Clear();

        await Assert.That(failures).IsEqualTo(0);
    }

    /// <summary>Verifies that a batch mutation raises each property change once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AddRange_RaisesEachPropertyChangeOnce()
    {
        using var list = new QuaternaryList<int>();
        var names = new List<string?>();
        list.PropertyChanged += (sender, args) => names.Add(args.PropertyName);

        list.AddRange(Enumerable.Range(0, SampleCount));

        await Assert.That(names.Count(static n => n == CountName)).IsEqualTo(1);
        await Assert.That(names.Count(static n => n == ItemName)).IsEqualTo(1);
    }

    /// <summary>Verifies the version increases once per effective mutation and not for no-ops.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Version_IncreasesOncePerEffectiveMutation()
    {
        using var list = new QuaternaryList<int>();
        var start = list.Version;

        list.Add(First);
        await Assert.That(list.Version).IsEqualTo(start + 1);

        list.AddRange([Second, Third]);
        await Assert.That(list.Version).IsEqualTo(start + Second);

        _ = list.Remove(MissingValue);
        await Assert.That(list.Version).IsEqualTo(start + Second);

        _ = list.Remove(First);
        await Assert.That(list.Version).IsEqualTo(start + Third);
    }

    /// <summary>Verifies the argument checks of the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_NullArguments_ThrowArgumentNull()
    {
        using var list = new QuaternaryList<string>();

        Action[] operations =
        [
            () => list.AddRange(null!),
            () => list.RemoveRange(null!),
            () => _ = list.RemoveMany(null!),
            () => list.Edit(null!),
            () => list.ReplaceAll(null!),
            () => list.CopyTo(null!, 0),
            () => list.AddIndex(null!, static s => s.Length),
            () => list.AddIndex<int>(IndexName, null!),
            () => _ = list.GetItemsBySecondaryIndex(null!, First),
        ];

        foreach (var operation in operations)
        {
            await Assert.That(operation).Throws<ArgumentNullException>();
        }
    }

    /// <summary>Verifies the argument checks of the dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_NullArguments_ThrowArgumentNull()
    {
        using var dictionary = new QuaternaryDictionary<string, string>();

        Action[] operations =
        [
            () => dictionary.AddRange(null!),
            () => dictionary.RemoveKeys(null!),
            () => _ = dictionary.RemoveMany(null!),
            () => dictionary.Edit(null!),
            () => dictionary.CopyTo(null!, 0),
            () => dictionary.AddValueIndex(null!, static s => s.Length),
            () => dictionary.AddValueIndex<int>(IndexName, null!),
            () => _ = dictionary.GetValuesBySecondaryIndex(null!, First),
        ];

        foreach (var operation in operations)
        {
            await Assert.That(operation).Throws<ArgumentNullException>();
        }
    }

    /// <summary>Verifies that CopyTo validates its destination.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyTo_InvalidDestination_Throws()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Enumerable.Range(0, Third));
        using var dictionary = new QuaternaryDictionary<int, int> { [First] = First, [Second] = Second };

        await Assert.That(() => list.CopyTo(new int[Second], 0)).Throws<ArgumentException>();
        await Assert.That(() => list.CopyTo(new int[Third], 1)).Throws<ArgumentException>();
        await Assert.That(() => list.CopyTo(new int[Third], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => dictionary.CopyTo(new KeyValuePair<int, int>[1], 0)).Throws<ArgumentException>();
        await Assert.That(() => dictionary.CopyTo(new KeyValuePair<int, int>[Second], -1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that indexing outside the list throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Indexer_OutOfRange_Throws()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Enumerable.Range(0, Third));

        await Assert.That(() => list[Third]).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => list[-1]).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that adding an index with an existing name replaces it and rebuilds from the current items.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AddIndex_SameNameDifferentKeyType_ReplacesTheIndex()
    {
        using var list = new QuaternaryList<int>();
        list.AddRange(Enumerable.Range(1, SampleCount - 1));
        list.AddIndex(IndexName, static i => i % Second);
        await Assert.That(list.GetItemsBySecondaryIndex(IndexName, First).Count()).IsEqualTo(Second);

        list.AddIndex(IndexName, static i => $"v{i}");

        await Assert.That(list.GetItemsBySecondaryIndex(IndexName, First).Any()).IsFalse();
        await Assert.That(list.GetItemsBySecondaryIndex(IndexName, "v3").ToArray()).IsEquivalentTo([Third]);
    }

    /// <summary>Verifies that unobserved single-item mutations and reads allocate nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnobservedSingleOperations_AllocateNothing()
    {
        using var list = new QuaternaryList<int>();
        using var dictionary = new QuaternaryDictionary<int, int>();
        for (var i = 0; i < AllocationKeys; i++)
        {
            list.Add(i);
            dictionary[i] = i;
        }

        Exercise(list, dictionary, WarmupIterations);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Exercise(list, dictionary, MeasuredIterations);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Adds, checks, and removes items until the list is disposed.</summary>
    /// <param name="list">The list to use.</param>
    /// <param name="offset">The first item identity for this worker.</param>
    /// <param name="unexpected">Receives any exception that is not an <see cref="ObjectDisposedException"/>.</param>
    private static void HammerUntilDisposed(QuaternaryList<int> list, int offset, System.Collections.Concurrent.ConcurrentQueue<Exception> unexpected)
    {
        try
        {
            for (var i = 0; i < DisposeIterations; i++)
            {
                list.Add(offset + i);
                _ = list.Contains(offset + i);
                _ = list.Remove(offset + i - 1);
                if (i % HeavyEvery != 0)
                {
                    continue;
                }

                _ = list.ToArray();
                list.AddRange([i, i + 1, i + Second]);
            }
        }
        catch (ObjectDisposedException)
        {
            // Expected once the list is disposed.
        }
        catch (Exception ex)
        {
            unexpected.Enqueue(ex);
        }
    }

    /// <summary>Runs single-item operations that must not allocate.</summary>
    /// <param name="list">The list to exercise.</param>
    /// <param name="dictionary">The dictionary to exercise.</param>
    /// <param name="iterations">The number of iterations.</param>
    private static void Exercise(QuaternaryList<int> list, QuaternaryDictionary<int, int> dictionary, int iterations)
    {
        for (var i = 0; i < iterations; i++)
        {
            var key = i % AllocationKeys;
            list.Add(AllocationOffset + key);
            _ = list.Contains(key);
            _ = list.Remove(AllocationOffset + key);
            dictionary.AddOrUpdate(key, i);
            _ = dictionary.TryGetValue(key, out _);
            _ = dictionary.TryAdd(AllocationOffset + key, i);
            _ = dictionary.Remove(AllocationOffset + key);
        }
    }
}
