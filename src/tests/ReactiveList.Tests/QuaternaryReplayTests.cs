// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies that a view built from a versioned snapshot and the versioned stream ends equal to the collection.</summary>
public sealed class QuaternaryReplayTests
{
    /// <summary>The number of writer threads.</summary>
    private const int WriterCount = 4;

    /// <summary>The number of operations each writer runs.</summary>
    private const int OperationsPerWriter = 3_000;

    /// <summary>The spacing between the identities used by different writers.</summary>
    private const int WriterSpacing = 1_000_000;

    /// <summary>Every nth added item is removed again.</summary>
    private const int RemoveEvery = 3;

    /// <summary>The number of finished operations after which the replay starts.</summary>
    private const int SubscribeAfter = 1_000;

    /// <summary>Verifies that replaying the versioned stream over a snapshot taken mid-stream reproduces the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_ReplayFromVersionedSnapshot_EndsEqualToTheList()
    {
        using var list = new QuaternaryList<int>();
        var replay = new System.Collections.Concurrent.ConcurrentDictionary<int, byte>();
        var progress = 0;
        var writers = StartWriters(
            WriterCount,
            writer =>
            {
                for (var i = 0; i < OperationsPerWriter; i++)
                {
                    var item = (writer * WriterSpacing) + i;
                    list.Add(item);
                    if (i % RemoveEvery == 0)
                    {
                        _ = list.Remove(item);
                    }

                    _ = Interlocked.Increment(ref progress);
                }
            });

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref progress) >= SubscribeAfter).ConfigureAwait(false);

        // Notifications that arrive before the snapshot is applied are held back, because a late delivery of a change older
        // than the snapshot would otherwise overwrite the snapshot's newer state before the version filter is armed.
        ReplayGate<int, byte> gate = new(replay);
        using var subscription = list.VersionedStream.Subscribe(
            notification => gate.Receive(notification.Notification, notification.Version, Apply));

        var snapshot = list.CopyVersioned(out var version);
        gate.Complete(version, snapshot, static (map, item) => map[item] = 0, Apply);

        await Task.WhenAll(writers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        var final = list.ToArray();
        await TestWaitHelpers.WaitUntilAsync(() => replay.Count == final.Length && Array.TrueForAll(final, replay.ContainsKey)).ConfigureAwait(false);

        await Assert.That(replay.Count).IsEqualTo(final.Length);
    }

    /// <summary>Verifies that replaying the versioned stream over a snapshot taken mid-stream reproduces the dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_ReplayFromVersionedSnapshot_EndsEqualToTheDictionary()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        var replay = new System.Collections.Concurrent.ConcurrentDictionary<int, int>();
        var progress = 0;
        var writers = StartWriters(
            WriterCount,
            writer =>
            {
                for (var i = 0; i < OperationsPerWriter; i++)
                {
                    var key = (writer * WriterSpacing) + i;
                    dictionary.AddOrUpdate(key, i);
                    dictionary.AddOrUpdate(key, i + 1);
                    if (i % RemoveEvery == 0)
                    {
                        _ = dictionary.Remove(key);
                    }

                    _ = Interlocked.Increment(ref progress);
                }
            });

        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref progress) >= SubscribeAfter).ConfigureAwait(false);

        // Notifications that arrive before the snapshot is applied are held back, because a late delivery of a change older
        // than the snapshot would otherwise overwrite the snapshot's newer value before the version filter is armed.
        ReplayGate<KeyValuePair<int, int>, int> gate = new(replay);
        using var subscription = dictionary.VersionedStream.Subscribe(
            notification => gate.Receive(notification.Notification, notification.Version, ApplyEntry));

        var snapshot = dictionary.CopyVersioned(out var version);
        gate.Complete(version, snapshot, static (map, entry) => map[entry.Key] = entry.Value, ApplyEntry);

        await Task.WhenAll(writers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        var final = dictionary.ToArray();
        await TestWaitHelpers.WaitUntilAsync(() => replay.Count == final.Length && Matches(final, replay)).ConfigureAwait(false);

        await Assert.That(replay.Count).IsEqualTo(final.Length);
    }

    /// <summary>Starts the writer threads.</summary>
    /// <param name="count">The number of writers.</param>
    /// <param name="body">The work one writer performs, given its number.</param>
    /// <returns>The writer tasks.</returns>
    private static Task[] StartWriters(int count, Action<int> body)
    {
        var writers = new Task[count];
        for (var w = 0; w < writers.Length; w++)
        {
            var writer = w;
            writers[w] = Task.Run(() => body(writer));
        }

        return writers;
    }

    /// <summary>Applies one list notification to the replayed set.</summary>
    /// <param name="replay">The replayed set.</param>
    /// <param name="notification">The notification to apply.</param>
    private static void Apply(System.Collections.Concurrent.ConcurrentDictionary<int, byte> replay, CacheNotify<int> notification)
    {
        if (notification.Action == CacheAction.Removed)
        {
            _ = replay.TryRemove(notification.Item, out _);
        }
        else
        {
            replay[notification.Item] = 0;
        }
    }

    /// <summary>Applies one dictionary notification to the replayed map.</summary>
    /// <param name="replay">The replayed map.</param>
    /// <param name="notification">The notification to apply.</param>
    private static void ApplyEntry(System.Collections.Concurrent.ConcurrentDictionary<int, int> replay, CacheNotify<KeyValuePair<int, int>> notification)
    {
        var entry = notification.Item;
        if (notification.Action == CacheAction.Removed)
        {
            _ = replay.TryRemove(entry.Key, out _);
        }
        else
        {
            replay[entry.Key] = entry.Value;
        }
    }

    /// <summary>Determines whether the replayed map holds every entry of the final array.</summary>
    /// <param name="final">The entries of the dictionary.</param>
    /// <param name="replay">The replayed map.</param>
    /// <returns><see langword="true"/> when every entry matches.</returns>
    private static bool Matches(KeyValuePair<int, int>[] final, System.Collections.Concurrent.ConcurrentDictionary<int, int> replay)
    {
        foreach (var entry in final)
        {
            if (!replay.TryGetValue(entry.Key, out var value) || value != entry.Value)
            {
                return false;
            }
        }

        return true;
    }
}
