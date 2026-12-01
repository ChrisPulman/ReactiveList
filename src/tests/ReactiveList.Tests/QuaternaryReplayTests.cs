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

        long snapshotVersion = 0;
        using var subscription = list.VersionedStream.Subscribe(
            notification =>
            {
                if (notification.Version <= Interlocked.Read(ref snapshotVersion))
                {
                    return;
                }

                Apply(replay, notification.Notification);
            });

        var snapshot = list.CopyVersioned(out var version);
        foreach (var item in snapshot)
        {
            replay[item] = 0;
        }

        _ = Interlocked.Exchange(ref snapshotVersion, version);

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

        long snapshotVersion = 0;
        using var subscription = dictionary.VersionedStream.Subscribe(
            notification =>
            {
                if (notification.Version <= Interlocked.Read(ref snapshotVersion))
                {
                    return;
                }

                var entry = notification.Notification.Item;
                if (notification.Notification.Action == CacheAction.Removed)
                {
                    _ = replay.TryRemove(entry.Key, out _);
                }
                else
                {
                    replay[entry.Key] = entry.Value;
                }
            });

        var snapshot = dictionary.CopyVersioned(out var version);
        foreach (var entry in snapshot)
        {
            replay[entry.Key] = entry.Value;
        }

        _ = Interlocked.Exchange(ref snapshotVersion, version);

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
