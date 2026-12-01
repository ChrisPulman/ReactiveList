// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A multi-threaded mixed workload against a dictionary with value indexes and streams.</summary>
internal sealed class DictionaryStressWorkload
{
    /// <summary>The seed multiplier that separates the workers.</summary>
    private const int SeedFactor = 37;

    /// <summary>The number of keys the value index uses.</summary>
    private const int ValueIndexKeys = 4;

    /// <summary>The name of the value index.</summary>
    private const string ModIndex = "mod";

    /// <summary>The seed that makes each worker's operation sequence reproducible.</summary>
    private readonly int _seed;

    /// <summary>The dictionary under stress.</summary>
    private readonly QuaternaryDictionary<int, int> _dictionary = [];

    /// <summary>Initializes a new instance of the <see cref="DictionaryStressWorkload"/> class.</summary>
    /// <param name="seed">The seed for the workers.</param>
    internal DictionaryStressWorkload(int seed) => _seed = seed;

    /// <summary>Runs the workload and checks the dictionary at quiescence.</summary>
    /// <returns>A task that completes when the checks pass.</returns>
    /// <exception cref="InvalidOperationException">The workload did not finish in time.</exception>
    internal async Task RunAsync()
    {
        _dictionary.AddValueIndex(ModIndex, static v => v % ValueIndexKeys);
        var workers = new Task[StressSettings.WorkerCount];
        for (var worker = 0; worker < workers.Length; worker++)
        {
            var random = new StressRandom(unchecked((_seed * SeedFactor) + worker));
            workers[worker] = Task.Run(() => Work(random));
        }

        try
        {
            await Task.WhenAll(workers).WaitAsync(StressSettings.Timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException($"Dictionary workload did not finish in time (seed {_seed}): deadlock suspected.");
        }

        Verify();
        _dictionary.Dispose();
    }

    /// <summary>Checks Count, contents, and every value index at quiescence.</summary>
    private void Verify()
    {
        var contents = _dictionary.ToArray();
        FuzzSupport.AreEqual(_dictionary.Count, contents.Length, "Count equals contents");
        FuzzSupport.AreEqual(_dictionary.Keys.Count, contents.Length, "Keys count equals contents");
        for (var key = 0; key < ValueIndexKeys; key++)
        {
            FuzzSupport.SameMultiset(
                _dictionary.GetValuesBySecondaryIndex(ModIndex, key),
                contents.Select(static p => p.Value).Where(v => v % ValueIndexKeys == key),
                $"value index {key}");
        }
    }

    /// <summary>Performs random operations until the budget is spent.</summary>
    /// <param name="random">The random source for this worker.</param>
    private void Work(StressRandom random)
    {
        Action<int, int>[] actions =
        [
            _dictionary.AddOrUpdate,
            _dictionary.AddOrUpdate,
            (key, value) => _ = _dictionary.TryAdd(key, value),
            (key, value) => _ = _dictionary.Remove(key),
            (key, value) => _ = _dictionary.Remove(key),
            (key, value) => _dictionary.AddRange([new(key, value), new(key + 1, value + 1)]),
            (key, value) => _dictionary.RemoveKeys([key, key + 1]),
            (key, value) => _ = _dictionary.RemoveMany(p => p.Value % StressSettings.RemoveModulus == value % StressSettings.RemoveModulus),
            (key, value) => _dictionary.Edit(d =>
            {
                d[key] = value;
                _ = d.Remove(key + 1);
            }),
            (key, value) =>
            {
                if (random.OneIn(StressSettings.RareOdds))
                {
                    _dictionary.Clear();
                }
            },
            (key, value) => _ = _dictionary.ToArray(),
            (key, value) => Enumerate(),
            (key, value) => _ = _dictionary.Keys.Count + _dictionary.Values.Count,
            (key, value) => _ = _dictionary.TryGetValue(key, out _) && _dictionary.GetValuesBySecondaryIndex(ModIndex, value % ValueIndexKeys).Any(),
            SubscribeBriefly,
            (key, value) => _dictionary[key] = value,
            (key, value) => CopyWhileSized(),
            (key, value) => _ = _dictionary.ContainsKey(key),
        ];

        for (var i = 0; i < StressSettings.OperationsPerWorker; i++)
        {
            actions[random.Next(actions.Length)](random.Next(StressSettings.Universe), random.Next(StressSettings.ValueRange));
        }
    }

    /// <summary>Enumerates the dictionary while it changes.</summary>
    private void Enumerate()
    {
        foreach (var pair in _dictionary)
        {
            _ = pair.Key;
        }
    }

    /// <summary>Subscribes to the stream, writes an entry, and unsubscribes.</summary>
    /// <param name="key">The key to write.</param>
    /// <param name="value">The value to write.</param>
    private void SubscribeBriefly(int key, int value)
    {
        using (_dictionary.Stream.Subscribe(static _ => { }))
        {
            _dictionary.AddOrUpdate(key, value);
        }
    }

    /// <summary>Copies the dictionary into an array sized from an earlier count.</summary>
    private void CopyWhileSized()
    {
        var copy = new KeyValuePair<int, int>[_dictionary.Count + StressSettings.CopySpare];
        try
        {
            _dictionary.CopyTo(copy, 0);
        }
        catch (ArgumentException)
        {
            // The dictionary grew after the array was sized.
        }
    }
}
