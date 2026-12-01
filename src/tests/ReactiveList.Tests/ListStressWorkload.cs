// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A multi-threaded mixed workload against a list with indexes, streams, and enumeration.</summary>
internal sealed class ListStressWorkload
{
    /// <summary>The seed multiplier that separates the workers.</summary>
    private const int SeedFactor = 31;

    /// <summary>The number of groups the item type uses.</summary>
    private const int GroupCount = 3;

    /// <summary>The stride used when reading by indexer.</summary>
    private const int IndexerStride = 7;

    /// <summary>The name of the group index.</summary>
    private const string GroupIndex = "group";

    /// <summary>The name of the identity index.</summary>
    private const string IdIndex = "id";

    /// <summary>The seed that makes each worker's operation sequence reproducible.</summary>
    private readonly int _seed;

    /// <summary>The list under stress.</summary>
    private readonly QuaternaryList<CollidingItem> _list = [];

    /// <summary>Initializes a new instance of the <see cref="ListStressWorkload"/> class.</summary>
    /// <param name="seed">The seed for the workers.</param>
    internal ListStressWorkload(int seed) => _seed = seed;

    /// <summary>Runs the workload and checks the list at quiescence.</summary>
    /// <returns>A task that completes when the checks pass.</returns>
    /// <exception cref="InvalidOperationException">The workload did not finish in time.</exception>
    internal async Task RunAsync()
    {
        _list.AddIndex(GroupIndex, static i => i.Group);
        _list.AddIndex(IdIndex, static x => x.Id % StressSettings.Universe);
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
            throw new InvalidOperationException($"List workload did not finish in time (seed {_seed}): deadlock suspected.");
        }

        Verify();
        _list.Dispose();
    }

    /// <summary>Creates an item from an identity.</summary>
    /// <param name="id">The item identity.</param>
    /// <returns>A new item.</returns>
    private static CollidingItem Make(int id) => new(id, id % GroupCount);

    /// <summary>Checks Count, contents, and every index at quiescence.</summary>
    private void Verify()
    {
        var contents = _list.ToArray();
        FuzzSupport.AreEqual(_list.Count, contents.Length, "Count equals contents");
        FuzzSupport.SameMultiset(_list.Snapshot(), contents, "Snapshot");
        for (var group = 0; group < GroupCount; group++)
        {
            FuzzSupport.SameMultiset(
                _list.GetItemsBySecondaryIndex(GroupIndex, group),
                contents.Where(i => i.Group == group),
                $"group index {group}");
        }

        for (var key = 0; key < StressSettings.Universe; key++)
        {
            FuzzSupport.SameMultiset(
                _list.GetItemsBySecondaryIndex(IdIndex, key),
                contents.Where(i => i.Id % StressSettings.Universe == key),
                $"id index {key}");
        }
    }

    /// <summary>Performs random operations until the budget is spent.</summary>
    /// <param name="random">The random source for this worker.</param>
    private void Work(StressRandom random)
    {
        Action<int>[] actions =
        [
            id => _list.Add(Make(id)),
            id => _list.Add(Make(id)),
            id => _list.Add(Make(id)),
            id => _ = _list.Remove(Make(id)),
            id => _ = _list.Remove(Make(id)),
            id => _list.AddRange([Make(id), Make(id + 1), Make(id)]),
            id => _list.RemoveRange([Make(id), Make(id)]),
            id => _ = _list.RemoveMany(x => x.Id % StressSettings.RemoveModulus == id % StressSettings.RemoveModulus),
            id => _list.Edit(c =>
            {
                c.Add(Make(id));
                _ = c.Remove(Make(id + 1));
            }),
            id =>
            {
                if (random.OneIn(StressSettings.RareOdds))
                {
                    _list.ReplaceAll([Make(id), Make(id + 1)]);
                }
            },
            _ =>
            {
                if (random.OneIn(StressSettings.RareOdds))
                {
                    _list.Clear();
                }
            },
            _ =>
            {
                if (random.OneIn(StressSettings.RareOdds))
                {
                    _list.AddIndex(IdIndex, static x => x.Id % StressSettings.Universe);
                }
            },
            id => _ = _list.ToArray(),
            _ => Enumerate(),
            id => _ = _list.Snapshot(),
            _ => ReadByIndexer(),
            id => _ = _list.Contains(Make(id)) && _list.GetItemsBySecondaryIndex(GroupIndex, id % GroupCount).Any(),
            SubscribeBriefly,
            _ => ToggleHandler(),
            _ => CopyWhileSized(),
        ];

        for (var i = 0; i < StressSettings.OperationsPerWorker; i++)
        {
            actions[random.Next(actions.Length)](random.Next(StressSettings.Universe));
        }
    }

    /// <summary>Enumerates the list while it changes.</summary>
    private void Enumerate()
    {
        foreach (var item in _list)
        {
            _ = item.Id;
        }
    }

    /// <summary>Subscribes to the stream, adds an item, and unsubscribes.</summary>
    /// <param name="id">The identity of the item to add.</param>
    private void SubscribeBriefly(int id)
    {
        using (_list.Stream.Subscribe(static _ => { }))
        {
            _list.Add(Make(id));
        }
    }

    /// <summary>Adds and removes a collection changed handler.</summary>
    private void ToggleHandler()
    {
        NotifyCollectionChangedEventHandler handler = static (_, _) => { };
        _list.CollectionChanged += handler;
        _list.CollectionChanged -= handler;
    }

    /// <summary>Copies the list into an array sized from an earlier count.</summary>
    private void CopyWhileSized()
    {
        var copy = new CollidingItem[_list.Count + StressSettings.CopySpare];
        try
        {
            _list.CopyTo(copy, 0);
        }
        catch (ArgumentException)
        {
            // The list grew after the array was sized.
        }
    }

    /// <summary>Reads items through the indexer while the list changes.</summary>
    private void ReadByIndexer()
    {
        var count = _list.Count;
        for (var i = 0; i < count; i += IndexerStride)
        {
            try
            {
                _ = _list[i];
            }
            catch (ArgumentOutOfRangeException)
            {
                // The list shrank after the count was read.
                return;
            }
        }
    }
}
