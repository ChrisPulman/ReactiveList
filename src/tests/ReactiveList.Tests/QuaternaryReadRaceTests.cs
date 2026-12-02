// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies that readers racing writers never fail and that snapshots pair exactly with notification versions.</summary>
public sealed class QuaternaryReadRaceTests
{
    /// <summary>The number of writer threads.</summary>
    private const int WriterCount = 4;

    /// <summary>The number of items each writer adds.</summary>
    private const int ItemsPerWriter = 1_500;

    /// <summary>The spacing between the item identities of different writers.</summary>
    private const int WriterSpacing = 1_000_000;

    /// <summary>The spare slots in arrays that receive a copy.</summary>
    private const int Spare = 4_096;

    /// <summary>Selects the write step from the low bits of the operation number.</summary>
    private const int StepMask = 3;

    /// <summary>The step that removes the item it just added.</summary>
    private const int RemoveStep = 0;

    /// <summary>The step that adds a pair of extra items.</summary>
    private const int RangeStep = 1;

    /// <summary>Selects the operations that clear the collection.</summary>
    private const int ClearMask = 255;

    /// <summary>The number of snapshots the pairing test keeps.</summary>
    private const int SnapshotCount = 40;

    /// <summary>The first key of the replaced entry in the update test.</summary>
    private const int FirstValue = 10;

    /// <summary>The second value of the replaced entry in the update test.</summary>
    private const int SecondValue = 20;

    /// <summary>The longest a writer keeps writing.</summary>
    private static readonly TimeSpan WriteBudget = TimeSpan.FromSeconds(10);

    /// <summary>The read paths exercised against a list.</summary>
    private static readonly Action<QuaternaryList<int>>[] ListReads =
    [
        static list => _ = list.ToArray(),
        static list => _ = list.Snapshot(),
        static list => list.CopyTo(new int[list.Count + Spare], 0),
        static list =>
        {
            foreach (var item in list)
            {
                _ = item;
            }
        },
        static list => _ = list.Contains(WriterCount),
        static list => _ = list.CopyVersioned(out _)
    ];

    /// <summary>The read paths exercised against a dictionary.</summary>
    private static readonly Action<QuaternaryDictionary<int, int>>[] DictionaryReads =
    [
        static dictionary => _ = dictionary.ToArray(),
        static dictionary =>
        {
            _ = dictionary.Keys;
            _ = dictionary.Values;
        },
        static dictionary => dictionary.CopyTo(new KeyValuePair<int, int>[dictionary.Count + Spare], 0),
        static dictionary =>
        {
            foreach (var pair in dictionary)
            {
                _ = pair;
            }
        },
        static dictionary => _ = dictionary.TryGetValue(WriterCount, out _),
        static dictionary => _ = dictionary.CopyVersioned(out _)
    ];

    /// <summary>Verifies that every list read path survives concurrent adds, removes, replacements and clears.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_ReadersRacingWriters_NeverThrow()
    {
        using var list = new QuaternaryList<int>();
        using var stop = new CancellationTokenSource();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var readers = new Task[ListReads.Length];
        for (var r = 0; r < readers.Length; r++)
        {
            var read = ListReads[r];
            readers[r] = RunOnOwnThread(() => ReadLoop(list, read, failures, stop.Token));
        }

        var writers = new Task[WriterCount];
        for (var w = 0; w < writers.Length; w++)
        {
            var worker = w;
            writers[w] = RunOnOwnThread(() => WriteList(list, worker));
        }

        await Task.WhenAll(writers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(readers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);

        await Assert.That(failures.IsEmpty).IsTrue();
    }

    /// <summary>Verifies that every dictionary read path survives concurrent writes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_ReadersRacingWriters_NeverThrow()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        using var stop = new CancellationTokenSource();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var readers = new Task[DictionaryReads.Length];
        for (var r = 0; r < readers.Length; r++)
        {
            var read = DictionaryReads[r];
            readers[r] = RunOnOwnThread(() => ReadLoop(dictionary, read, failures, stop.Token));
        }

        var writers = new Task[WriterCount];
        for (var w = 0; w < writers.Length; w++)
        {
            var worker = w;
            writers[w] = RunOnOwnThread(() => WriteDictionary(dictionary, worker));
        }

        await Task.WhenAll(writers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(readers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);

        await Assert.That(failures.IsEmpty).IsTrue();
    }

    /// <summary>Verifies that replacing a dictionary value reports the replaced entry.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_AddOrUpdate_ReportsThePreviousEntry()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        var updates = new System.Collections.Concurrent.ConcurrentQueue<CacheNotify<KeyValuePair<int, int>>>();
        using var subscription = dictionary.Stream.Subscribe(n =>
        {
            if (n.Action == CacheAction.Updated)
            {
                updates.Enqueue(n);
            }
        });

        dictionary.AddOrUpdate(1, FirstValue);
        dictionary.AddOrUpdate(1, SecondValue);

        await TestWaitHelpers.WaitUntilAsync(() => updates.Count == 1).ConfigureAwait(false);
        _ = updates.TryDequeue(out var update);
        KeyValuePair<int, int> expectedItem = new(1, SecondValue);
        KeyValuePair<int, int> expectedPrevious = new(1, FirstValue);
        await Assert.That(update!.Item).IsEqualTo(expectedItem);
        await Assert.That(update.Previous).IsEqualTo(expectedPrevious);
    }

    /// <summary>Verifies that a list snapshot contains exactly the items whose notification version is at most the snapshot version.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_VersionedSnapshot_PairsExactlyWithNotificationVersions()
    {
        using var list = new QuaternaryList<int>();
        var delivered = new System.Collections.Concurrent.ConcurrentQueue<(int Item, long Version)>();
        using var subscription = list.VersionedStream.Subscribe(n => delivered.Enqueue((n.Notification.Item, n.Version)));

        var snapshots = new List<(HashSet<int> Items, long Version)>();
        var writers = new Task[WriterCount];
        for (var w = 0; w < writers.Length; w++)
        {
            var worker = w;
            writers[w] = Task.Run(() =>
            {
                for (var i = 0; i < ItemsPerWriter; i++)
                {
                    list.Add((worker * WriterSpacing) + i);
                }
            });
        }

        for (var s = 0; s < SnapshotCount; s++)
        {
            var items = list.CopyVersioned(out var version);
            snapshots.Add(([.. items], version));
            await Task.Yield();
        }

        await Task.WhenAll(writers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        await TestWaitHelpers.WaitUntilAsync(() => delivered.Count == WriterCount * ItemsPerWriter).ConfigureAwait(false);

        foreach (var (items, version) in snapshots)
        {
            foreach (var (item, itemVersion) in delivered)
            {
                await Assert.That(items.Contains(item)).IsEqualTo(itemVersion <= version);
            }
        }
    }

    /// <summary>Verifies that a dictionary snapshot contains exactly the entries whose notification version is at most the snapshot version.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_VersionedSnapshot_PairsExactlyWithNotificationVersions()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        var delivered = new System.Collections.Concurrent.ConcurrentQueue<(int Key, long Version)>();
        using var subscription = dictionary.VersionedStream.Subscribe(n => delivered.Enqueue((n.Notification.Item.Key, n.Version)));

        var snapshots = new List<(HashSet<int> Keys, long Version)>();
        var writers = new Task[WriterCount];
        for (var w = 0; w < writers.Length; w++)
        {
            var worker = w;
            writers[w] = Task.Run(() =>
            {
                for (var i = 0; i < ItemsPerWriter; i++)
                {
                    dictionary.AddOrUpdate((worker * WriterSpacing) + i, i);
                }
            });
        }

        for (var s = 0; s < SnapshotCount; s++)
        {
            var entries = dictionary.CopyVersioned(out var version);
            var keys = new HashSet<int>();
            foreach (var entry in entries)
            {
                _ = keys.Add(entry.Key);
            }

            snapshots.Add((keys, version));
            await Task.Yield();
        }

        await Task.WhenAll(writers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        await TestWaitHelpers.WaitUntilAsync(() => delivered.Count == WriterCount * ItemsPerWriter).ConfigureAwait(false);

        foreach (var (keys, version) in snapshots)
        {
            foreach (var (key, keyVersion) in delivered)
            {
                await Assert.That(keys.Contains(key)).IsEqualTo(keyVersion <= version);
            }
        }
    }

    /// <summary>Runs a loop on a thread of its own, so spinning readers cannot keep the writers waiting for a pool thread.</summary>
    /// <param name="loop">The loop.</param>
    /// <returns>A task that completes when the loop returns.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task RunOnOwnThread(Action loop) =>
        Task.Factory.StartNew(loop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Gets whether a writer may keep going. A write waits for every spinning reader to leave its lock, which is slow on a
    /// small machine, so the writers stop after a fixed time instead of a fixed count. A deadlock still reaches the test timeout.
    /// </summary>
    /// <param name="started">The timestamp at which the writer started.</param>
    /// <returns><see langword="true"/> while the writer is inside its time budget.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool WithinBudget(long started) => System.Diagnostics.Stopwatch.GetElapsedTime(started) < WriteBudget;

    /// <summary>Runs a read path against a list until cancelled.</summary>
    /// <param name="list">The list to read.</param>
    /// <param name="read">The read path.</param>
    /// <param name="failures">Receives any exception.</param>
    /// <param name="token">Cancels the loop.</param>
    private static void ReadLoop(
        QuaternaryList<int> list,
        Action<QuaternaryList<int>> read,
        System.Collections.Concurrent.ConcurrentQueue<Exception> failures,
        CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                read(list);
            }
        }
        catch (Exception ex)
        {
            failures.Enqueue(ex);
        }
    }

    /// <summary>Runs a read path against a dictionary until cancelled.</summary>
    /// <param name="dictionary">The dictionary to read.</param>
    /// <param name="read">The read path.</param>
    /// <param name="failures">Receives any exception.</param>
    /// <param name="token">Cancels the loop.</param>
    private static void ReadLoop(
        QuaternaryDictionary<int, int> dictionary,
        Action<QuaternaryDictionary<int, int>> read,
        System.Collections.Concurrent.ConcurrentQueue<Exception> failures,
        CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                read(dictionary);
            }
        }
        catch (Exception ex)
        {
            failures.Enqueue(ex);
        }
    }

    /// <summary>Applies a mixed write workload to a list.</summary>
    /// <param name="list">The list to write.</param>
    /// <param name="worker">The writer index.</param>
    private static void WriteList(QuaternaryList<int> list, int worker)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < ItemsPerWriter && WithinBudget(started); i++)
        {
            var item = (worker * WriterSpacing) + i;
            list.Add(item);
            var step = i & StepMask;
            if (step == RemoveStep)
            {
                _ = list.Remove(item);
            }
            else if (step == RangeStep)
            {
                list.AddRange([item + 1, item + WriterCount]);
            }

            if ((i & ClearMask) == ClearMask)
            {
                list.Clear();
            }
        }
    }

    /// <summary>Applies a mixed write workload to a dictionary.</summary>
    /// <param name="dictionary">The dictionary to write.</param>
    /// <param name="worker">The writer index.</param>
    private static void WriteDictionary(QuaternaryDictionary<int, int> dictionary, int worker)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < ItemsPerWriter && WithinBudget(started); i++)
        {
            var key = (worker * WriterSpacing) + i;
            dictionary.AddOrUpdate(key, i);
            var step = i & StepMask;
            if (step == RemoveStep)
            {
                _ = dictionary.Remove(key);
            }
            else if (step == RangeStep)
            {
                dictionary.AddRange([new(key + 1, i), new(key + WriterCount, i)]);
            }

            if ((i & ClearMask) == ClearMask)
            {
                dictionary.Clear();
            }
        }
    }
}
