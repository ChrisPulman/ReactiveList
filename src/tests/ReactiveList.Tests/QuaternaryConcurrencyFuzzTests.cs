// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Stresses the quaternary collections from many threads and checks linearizability and quiescent consistency.</summary>
public sealed class QuaternaryConcurrencyFuzzTests
{
    /// <summary>The number of seeds each stress test tries.</summary>
    private const int SeedCount = 4;

    /// <summary>The number of rounds of the racing index tests.</summary>
    private const int RaceRounds = 20;

    /// <summary>The highest item identity the linearizability generators produce.</summary>
    private const int ParallelItemMax = 5;

    /// <summary>The longest initial item list the linearizability generators produce.</summary>
    private const int ParallelInitialMax = 6;

    /// <summary>The number of linearizability iterations.</summary>
    private const int ParallelIterations = 60;

    /// <summary>The seed multiplier of the list replay test.</summary>
    private const int ListReplaySeedFactor = 7_919;

    /// <summary>The seed multiplier of the dictionary replay test.</summary>
    private const int DictionaryReplaySeedFactor = 104_729;

    /// <summary>The number of items each racing adder adds.</summary>
    private const int AddsPerRacer = 500;

    /// <summary>The spacing between the item identities of different racers.</summary>
    private const int RacerSpacing = 1000;

    /// <summary>The number of operations each clear racer performs.</summary>
    private const int ClearRaceOperations = 400;

    /// <summary>How often the clearing racer clears instead of adding.</summary>
    private const int ClearEvery = 25;

    /// <summary>Verifies that parallel list operations are linearizable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task List_ParallelOperations_AreLinearizable()
    {
        var item = Gen.Int[0, ParallelItemMax];
        Check.SampleParallel(
            item.List[0, ParallelInitialMax].Select(static items =>
            {
                var list = new QuaternaryList<int>();
                list.AddRange(items);
                return list;
            }),
            item.Operation<QuaternaryList<int>>(static (list, i) => list.Add(i)),
            item.Operation<QuaternaryList<int>>(static (list, i) => _ = list.Remove(i)),
            item.Operation<QuaternaryList<int>>(static (list, i) => list.AddRange([i, i + 1])),
            ConcurrencyFuzzHelpers.SameListContents,
            iter: ParallelIterations,
            print: static list => string.Join(",", list.ToArray()));
        return Task.CompletedTask;
    }

    /// <summary>Verifies that parallel dictionary operations are linearizable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Dictionary_ParallelOperations_AreLinearizable()
    {
        var item = Gen.Int[0, ParallelItemMax];
        Check.SampleParallel(
            item.List[0, ParallelInitialMax].Select(static items =>
            {
                var dictionary = new QuaternaryDictionary<int, int>();
                foreach (var i in items)
                {
                    dictionary[i] = i;
                }

                return dictionary;
            }),
            item.Operation<QuaternaryDictionary<int, int>>(static (dictionary, i) => dictionary.AddOrUpdate(i, i + i)),
            item.Operation<QuaternaryDictionary<int, int>>(static (dictionary, i) => _ = dictionary.Remove(i)),
            item.Operation<QuaternaryDictionary<int, int>>(static (dictionary, i) => _ = dictionary.TryAdd(i, i)),
            ConcurrencyFuzzHelpers.SameDictionaryContents,
            iter: ParallelIterations,
            print: static dictionary => string.Join(",", dictionary.Select(static p => $"{p.Key}={p.Value}")));
        return Task.CompletedTask;
    }

    /// <summary>Verifies list consistency at quiescence after a mixed multi-threaded workload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_MixedWorkload_StaysConsistent()
    {
        for (var seed = 1; seed <= SeedCount; seed++)
        {
            await new ListStressWorkload(seed).RunAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Verifies dictionary consistency at quiescence after a mixed multi-threaded workload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_MixedWorkload_StaysConsistent()
    {
        for (var seed = 1; seed <= SeedCount; seed++)
        {
            await new DictionaryStressWorkload(seed).RunAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Verifies that a stream replaying notifications always ends equal to the list, so notifications keep mutation order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_StreamReplay_MatchesListAfterConflictingWrites()
    {
        for (var seed = 1; seed <= SeedCount; seed++)
        {
            using var list = new QuaternaryList<int>();
            var replica = new ListReplica();
            using var subscription = list.Stream.Subscribe(replica.Apply);

            var workers = new Task[StressSettings.WorkerCount];
            for (var worker = 0; worker < workers.Length; worker++)
            {
                var random = new StressRandom(unchecked((seed * ListReplaySeedFactor) + worker));
                workers[worker] = Task.Run(() => ConcurrencyFuzzHelpers.ConflictingWrites(list, random));
            }

            await Task.WhenAll(workers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
            await TestWaitHelpers.WaitUntilAsync(() => replica.Matches(list.ToArray())).ConfigureAwait(false);
            await Assert.That(replica.WentNegative).IsFalse();
        }
    }

    /// <summary>Verifies that a stream replaying dictionary notifications ends equal to the dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dictionary_StreamReplay_MatchesDictionaryAfterConflictingWrites()
    {
        for (var seed = 1; seed <= SeedCount; seed++)
        {
            using var dictionary = new QuaternaryDictionary<int, int>();
            var replica = new Dictionary<int, int>();
            var gate = new Lock();
            using var subscription = dictionary.Stream.Subscribe(n => ConcurrencyFuzzHelpers.ApplyToReplica(replica, gate, n));

            var workers = new Task[StressSettings.WorkerCount];
            for (var worker = 0; worker < workers.Length; worker++)
            {
                var random = new StressRandom(unchecked((seed * DictionaryReplaySeedFactor) + worker));
                workers[worker] = Task.Run(() => ConcurrencyFuzzHelpers.ConflictingDictionaryWrites(dictionary, random));
            }

            await Task.WhenAll(workers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
            await TestWaitHelpers.WaitUntilAsync(() => ConcurrencyFuzzHelpers.ReplicaMatches(dictionary, replica, gate)).ConfigureAwait(false);
        }
    }

    /// <summary>Verifies that an index added while items are being added ends up complete.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_AddIndexDuringAdds_IndexesEveryItem()
    {
        for (var round = 0; round < RaceRounds; round++)
        {
            using var list = new QuaternaryList<int>();
            var tasks = new List<Task>();
            for (var worker = 0; worker < StressSettings.WorkerCount; worker++)
            {
                var start = worker * RacerSpacing;
                tasks.Add(Task.Run(() =>
                {
                    for (var i = 0; i < AddsPerRacer; i++)
                    {
                        list.Add(start + i);
                    }
                }));
            }

            tasks.Add(Task.Run(() => list.AddIndex(ConcurrencyFuzzHelpers.ModIndex, static i => i % ConcurrencyFuzzHelpers.IndexModulus)));
            await Task.WhenAll(tasks).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);

            ConcurrencyFuzzHelpers.AssertIndexMatchesContents(list);
        }
    }

    /// <summary>Verifies that Clear and Add racing together leave the indexes equal to the contents.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_ClearRacingAdds_KeepsIndexesEqualToContents()
    {
        for (var round = 0; round < RaceRounds; round++)
        {
            using var list = new QuaternaryList<int>();
            list.AddIndex(ConcurrencyFuzzHelpers.ModIndex, static i => i % ConcurrencyFuzzHelpers.IndexModulus);
            var tasks = new Task[StressSettings.WorkerCount];
            for (var worker = 0; worker < tasks.Length; worker++)
            {
                var start = worker * RacerSpacing;
                var clears = worker == 0;
                tasks[worker] = Task.Run(() =>
                {
                    for (var i = 0; i < ClearRaceOperations; i++)
                    {
                        if (clears && i % ClearEvery == 0)
                        {
                            list.Clear();
                        }
                        else
                        {
                            list.Add(start + i);
                        }
                    }
                });
            }

            await Task.WhenAll(tasks).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
            ConcurrencyFuzzHelpers.AssertIndexMatchesContents(list);
        }
    }
}
