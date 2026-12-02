// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Provides comparisons and conflicting write workloads for the concurrency tests.</summary>
internal static class ConcurrencyFuzzHelpers
{
    /// <summary>The modulus that groups items in the race indexes.</summary>
    internal const int IndexModulus = 16;

    /// <summary>The name of the modulus index.</summary>
    internal const string ModIndex = "mod";

    /// <summary>The odds against a clear in the dictionary replay workload.</summary>
    private const int ClearOdds = 20;

    /// <summary>Compares two lists by contents.</summary>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns><see langword="true"/> when both hold the same items with the same multiplicities.</returns>
    internal static bool SameListContents(QuaternaryList<int> left, QuaternaryList<int> right)
    {
        var a = left.ToArray();
        var b = right.ToArray();
        Array.Sort(a);
        Array.Sort(b);
        return left.Count == a.Length && right.Count == b.Length && a.AsSpan().SequenceEqual(b);
    }

    /// <summary>Compares two dictionaries by contents.</summary>
    /// <param name="left">The first dictionary.</param>
    /// <param name="right">The second dictionary.</param>
    /// <returns><see langword="true"/> when both hold the same pairs.</returns>
    internal static bool SameDictionaryContents(QuaternaryDictionary<int, int> left, QuaternaryDictionary<int, int> right)
    {
        var a = left.ToArray().OrderBy(static p => p.Key).ToArray();
        var b = right.ToArray().OrderBy(static p => p.Key).ToArray();
        return left.Count == a.Length && right.Count == b.Length && a.AsSpan().SequenceEqual(b);
    }

    /// <summary>Checks whether a replayed dictionary equals the dictionary it follows.</summary>
    /// <param name="dictionary">The dictionary that was mutated.</param>
    /// <param name="replica">The replayed copy.</param>
    /// <param name="gate">The lock guarding the replica.</param>
    /// <returns><see langword="true"/> when both hold the same pairs.</returns>
    internal static bool ReplicaMatches(QuaternaryDictionary<int, int> dictionary, Dictionary<int, int> replica, Lock gate)
    {
        lock (gate)
        {
            var actual = dictionary.ToArray();
            return actual.Length == replica.Count && Enumerable.All(actual, p => replica.TryGetValue(p.Key, out var v) && v == p.Value);
        }
    }

    /// <summary>Checks that the "mod" index of a list matches its contents.</summary>
    /// <param name="list">The list to check.</param>
    internal static void AssertIndexMatchesContents(QuaternaryList<int> list)
    {
        var contents = list.ToArray();
        FuzzSupport.AreEqual(list.Count, contents.Length, "Count equals contents");
        for (var key = 0; key < IndexModulus; key++)
        {
            FuzzSupport.SameMultiset(
                list.GetItemsBySecondaryIndex(ModIndex, key),
                contents.Where(i => i % IndexModulus == key),
                $"index key {key}");
        }
    }

    /// <summary>Performs conflicting writes on a small item universe.</summary>
    /// <param name="list">The list to mutate.</param>
    /// <param name="random">The random source for this worker.</param>
    internal static void ConflictingWrites(QuaternaryList<int> list, StressRandom random)
    {
        Action<int>[] actions =
        [
            list.Add,
            list.Add,
            list.Add,
            i => _ = list.Remove(i),
            i => _ = list.Remove(i),
            i => list.AddRange([i, i + 1, i]),
            i => list.RemoveRange([i, i + 1]),
            i => _ = list.RemoveMany(x => x % StressSettings.RemoveModulus == i % StressSettings.RemoveModulus),
            i =>
            {
                if (random.OneIn(StressSettings.RareOdds))
                {
                    list.Clear();
                }
            },
        ];

        for (var i = 0; i < StressSettings.OperationsPerWorker; i++)
        {
            actions[random.Next(actions.Length)](random.Next(StressSettings.Universe));
        }
    }

    /// <summary>Performs conflicting writes on a small key universe.</summary>
    /// <param name="dictionary">The dictionary to mutate.</param>
    /// <param name="random">The random source for this worker.</param>
    internal static void ConflictingDictionaryWrites(QuaternaryDictionary<int, int> dictionary, StressRandom random)
    {
        Action<int>[] actions =
        [
            k => dictionary.AddOrUpdate(k, random.Next(StressSettings.ValueRange)),
            k => dictionary.AddOrUpdate(k, random.Next(StressSettings.ValueRange)),
            k => _ = dictionary.TryAdd(k, random.Next(StressSettings.ValueRange)),
            k => _ = dictionary.Remove(k),
            k => _ = dictionary.Remove(k),
            k => dictionary.AddRange([new(k, 1), new(k + 1, 1)]),
            k => dictionary.RemoveKeys([k, k + 1]),
            k =>
            {
                if (random.OneIn(ClearOdds))
                {
                    dictionary.Clear();
                }
            },
        ];

        for (var i = 0; i < StressSettings.OperationsPerWorker; i++)
        {
            actions[random.Next(actions.Length)](random.Next(StressSettings.Universe));
        }
    }

    /// <summary>Applies a dictionary notification to a replica of the dictionary.</summary>
    /// <param name="replica">The replica to update.</param>
    /// <param name="gate">The lock guarding the replica.</param>
    /// <param name="notification">The notification to apply.</param>
    internal static void ApplyToReplica(Dictionary<int, int> replica, Lock gate, CacheNotify<KeyValuePair<int, int>> notification)
    {
        lock (gate)
        {
            switch (notification.Action)
            {
                case CacheAction.Added or CacheAction.Updated:
                {
                    replica[notification.Item.Key] = notification.Item.Value;
                    break;
                }

                case CacheAction.Removed:
                {
                    _ = replica.Remove(notification.Item.Key);
                    break;
                }

                case CacheAction.Cleared:
                {
                    replica.Clear();
                    break;
                }

                case CacheAction.BatchAdded:
                {
                    for (var i = 0; i < notification.Batch!.Count; i++)
                    {
                        replica[notification.Batch.Items[i].Key] = notification.Batch.Items[i].Value;
                    }

                    break;
                }

                case CacheAction.BatchRemoved:
                {
                    for (var i = 0; i < notification.Batch!.Count; i++)
                    {
                        _ = replica.Remove(notification.Batch.Items[i].Key);
                    }

                    break;
                }

                default:
                    break;
            }
        }
    }
}
