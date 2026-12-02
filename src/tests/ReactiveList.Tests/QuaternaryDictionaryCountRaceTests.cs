// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A lock-free read of a sharded dictionary's count stays within the range of states the writer produced.</summary>
public sealed class QuaternaryDictionaryCountRaceTests
{
    /// <summary>The number of keys the writer adds and removes in each round.</summary>
    private const int KeysPerRound = 4;

    /// <summary>The number of add, remove and clear rounds.</summary>
    private const int Rounds = 400_000;

    /// <summary>The count read while a writer adds and removes keys is never negative and never above the writer's peak.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Count_ReadWhileAWriterAddsAndRemoves_StaysInRange()
    {
        using var dictionary = new QuaternaryDictionary<int, int>();
        using var started = new ManualResetEventSlim(false);
        var done = 0;
        var lowest = 0;
        var highest = 0;

        var reader = Task.Run(() =>
        {
            started.Set();
            while (Volatile.Read(ref done) == 0)
            {
                var count = dictionary.Count;
                if (count < lowest)
                {
                    lowest = count;
                }

                if (count > highest)
                {
                    highest = count;
                }
            }
        });

        var writer = Task.Run(() =>
        {
            started.Wait();
            for (var round = 0; round < Rounds; round++)
            {
                for (var key = 0; key < KeysPerRound; key++)
                {
                    dictionary.Add(key, round);
                }

                for (var key = 0; key < KeysPerRound; key++)
                {
                    _ = dictionary.Remove(key);
                }

                // A clear rewinds the shard's entry position, so the next round's removals refill its free list.
                dictionary.Clear();
            }

            Volatile.Write(ref done, 1);
        });

        await Task.WhenAll(reader, writer);

        await Assert.That(lowest).IsEqualTo(0);
        await Assert.That(highest).IsLessThanOrEqualTo(KeysPerRound);
    }
}
