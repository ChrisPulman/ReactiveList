// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>
/// After any random sequence of public mutators, a replica built from <c>CopyVersioned</c> plus <c>VersionedStream</c> must equal the collection.
/// </summary>
public sealed class VersionedReplicaFuzzTests
{
    /// <summary>The number of random scenarios per collection.</summary>
    private const int Scenarios = 250;

    /// <summary>The number of operations in each scenario.</summary>
    private const int Steps = 45;

    /// <summary>The range of generated values; a small range keeps duplicates frequent.</summary>
    private const int Values = 9;

    /// <summary>The divisor used by predicate-based operations and index keys.</summary>
    private const int Divisor = 3;

    /// <summary>The name of the index maintained by the quaternary scenarios.</summary>
    private const string IndexName = "mod";

    /// <summary>The operations on a reactive list; operations that do not fit the current contents do nothing.</summary>
    private static readonly Action<Scenario<ReactiveList<int>>, Step>[] ListOperations =
    [
        static (s, p) => s.Collection.Add(p.A),
        static (s, p) => s.Collection.Insert(p.C % (s.Collection.Count + 1), p.A),
        static (s, p) => s.Collection.InsertRange(p.C % (s.Collection.Count + 1), [p.A, p.B, p.A]),
        static (s, p) => _ = s.Collection.Remove(p.A),
        static (s, p) => s.Collection.Remove([p.A, p.B, p.A]),
        static (s, p) =>
        {
            if (s.Collection.Count > 0)
            {
                s.Collection.RemoveAt(p.C % s.Collection.Count);
            }
        },
        static (s, p) =>
        {
            if (s.Collection.Count > 1)
            {
                s.Collection.RemoveRange(p.C % (s.Collection.Count - 1), 1);
            }
        },
        static (s, p) => _ = s.Collection.RemoveMany(value => value % Divisor == p.A % Divisor),
        static (s, p) => s.Collection.ReplaceAll([p.B, p.A, p.B]),
        static (s, p) => s.Collection.Update(p.A, p.B),
        static (s, p) =>
        {
            if (s.Collection.Count > 0)
            {
                s.Collection[p.C % s.Collection.Count] = p.B;
            }
        },
        static (s, p) =>
        {
            if (s.Collection.Count > 1)
            {
                s.Collection.Move(p.C % s.Collection.Count, p.A % s.Collection.Count);
            }
        },
        static (s, _) => s.Collection.Clear(),
        static (s, _) => s.Collection.ClearWithoutDeallocation(notifyChange: false),
        static (s, _) => s.Collection.ClearWithoutDeallocation(notifyChange: true),
        static (s, p) => s.Collection.Edit(editor =>
        {
            editor.Add(p.A);
            _ = editor.Remove(p.B);
            if (editor.Count > 1)
            {
                editor.Move(0, editor.Count - 1);
            }
        }),
        static (s, p) => s.Collection.AddRange([p.A, p.B]),
        static (s, p) => s.Collection.AddRange(new ReadOnlySpan<int>([p.A, p.B, p.B])),
        static (s, p) => _ = ((IList)s.Collection).Add(p.A),
        static (s, p) => ToggleDeferral(s, s.Collection.DeferNotifications, p),
        static (s, p) => ToggleDeferral(s, s.Collection.DeferNotifications, p),
    ];

    /// <summary>The operations on a quaternary list.</summary>
    private static readonly Action<Scenario<QuaternaryList<int>>, Step>[] QuaternaryListOperations =
    [
        static (s, p) => s.Collection.Add(p.A),
        static (s, p) => s.Collection.Add(p.B),
        static (s, p) => _ = s.Collection.Remove(p.A),
        static (s, _) => s.Collection.Clear(),
        static (s, p) => s.Collection.AddRange([p.A, p.B, p.A]),
        static (s, p) => s.Collection.RemoveRange([p.A, p.B, p.A]),
        static (s, p) => _ = s.Collection.RemoveMany(value => value % Divisor == p.A % Divisor),
        static (s, p) => s.Collection.ReplaceAll([p.B, p.A, p.B]),
        static (s, p) => s.Collection.Edit(editor =>
        {
            editor.Add(p.A);
            _ = editor.Remove(p.B);
        }),
        static (s, _) => s.Collection.Edit(static editor => editor.Clear()),
        static (s, _) =>
        {
            s.Collection.AddIndex(IndexName, static value => value % Divisor);
            s.Indexed.Value = true;
        },
        static (s, p) => ToggleDeferral(s, s.Collection.DeferNotifications, p),
        static (s, p) => ToggleDeferral(s, s.Collection.DeferNotifications, p),
    ];

    /// <summary>The operations on a quaternary dictionary.</summary>
    private static readonly Action<Scenario<QuaternaryDictionary<int, int>>, Step>[] DictionaryOperations =
    [
        static (s, p) => _ = s.Collection.TryAdd(p.A, p.B),
        static (s, p) => s.Collection.AddOrUpdate(p.A, p.B),
        static (s, p) => _ = s.Collection.Remove(p.A),
        static (s, p) => _ = s.Collection.Remove(new KeyValuePair<int, int>(p.A, p.B)),
        static (s, _) => s.Collection.Clear(),
        static (s, p) => s.Collection.AddRange([new(p.A, p.B), new(p.B, p.A), new(p.A, p.A)]),
        static (s, p) => s.Collection.RemoveKeys([p.A, p.B]),
        static (s, p) => _ = s.Collection.RemoveMany(pair => pair.Value % Divisor == p.A % Divisor),
        static (s, p) => s.Collection.Edit(editor =>
        {
            editor[p.A] = p.B;
            _ = editor.Remove(p.B);
        }),
        static (s, _) => s.Collection.Edit(static editor => editor.Clear()),
        static (s, _) =>
        {
            s.Collection.AddValueIndex(IndexName, static value => value % Divisor);
            s.Indexed.Value = true;
        },
        static (s, p) => ToggleDeferral(s, s.Collection.DeferNotifications, p),
        static (s, p) => ToggleDeferral(s, s.Collection.DeferNotifications, p),
    ];

    /// <summary>A replica of a <see cref="ReactiveList{T}"/> ends equal to it after random mutators, including silent clears and deferrals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReactiveList_Replica_EqualsListAfterRandomMutators()
    {
        for (var seed = 0; seed < Scenarios; seed++)
        {
            var random = new StressRandom(seed);
            using var list = new ReactiveList<int>(RandomItems(random));
            var scenario = new Scenario<ReactiveList<int>>(list);
            using var replica = Run(scenario, random, ListOperations, static l => new VersionedListReplica<int>(l));

            await Assert.That(replica.Snapshot()).IsEquivalentTo(list.ToArray(), CollectionOrdering.Matching).Because($"seed {seed}");
        }
    }

    /// <summary>A replica of a <see cref="QuaternaryList{T}"/> ends equal to it after random mutators, deferrals and index changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryList_Replica_EqualsListAfterRandomMutators()
    {
        for (var seed = 0; seed < Scenarios; seed++)
        {
            var random = new StressRandom(seed);
            using var list = new QuaternaryList<int>();
            list.AddRange(RandomItems(random));
            var scenario = new Scenario<QuaternaryList<int>>(list);
            using var replica = Run(scenario, random, QuaternaryListOperations, static l => new VersionedListReplica<int>(l));

            await WaitUntilEqualAsync(seed, replica, list);
            if (scenario.Indexed.Value)
            {
                AssertIndexMatches(seed, list.ToArray(), key => list.GetItemsBySecondaryIndex(IndexName, key));
            }
        }
    }

    /// <summary>A replica of a <see cref="QuaternaryDictionary{TKey, TValue}"/> ends equal to it after random mutators, deferrals and index changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuaternaryDictionary_Replica_EqualsDictionaryAfterRandomMutators()
    {
        for (var seed = 0; seed < Scenarios; seed++)
        {
            var random = new StressRandom(seed);
            using var dictionary = new QuaternaryDictionary<int, int>();
            dictionary.AddRange(RandomPairs(random));
            var scenario = new Scenario<QuaternaryDictionary<int, int>>(dictionary);
            using var replica = Run(scenario, random, DictionaryOperations, static d => new VersionedDictionaryReplica(d));

            await TestWaitHelpers.WaitUntilAsync(() => Sorted(dictionary.ToArray()).SequenceEqual(replica.Snapshot()));
            if (scenario.Indexed.Value)
            {
                AssertIndexMatches(
                    seed,
                    [.. dictionary.ToArray().Select(static pair => pair.Value)],
                    key => dictionary.GetValuesBySecondaryIndex(IndexName, key));
            }
        }
    }

    /// <summary>Runs the random operations and attaches the replica part-way through.</summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <typeparam name="TReplica">The replica type.</typeparam>
    /// <param name="scenario">The collection and its open deferrals.</param>
    /// <param name="random">The random source.</param>
    /// <param name="operations">The operations to choose from.</param>
    /// <param name="attach">Creates the replica for the collection.</param>
    /// <returns>The replica, after every deferral was released.</returns>
    private static TReplica Run<TCollection, TReplica>(
        Scenario<TCollection> scenario,
        StressRandom random,
        Action<Scenario<TCollection>, Step>[] operations,
        Func<TCollection, TReplica> attach)
        where TCollection : class
        where TReplica : IDisposable
    {
        TReplica? replica = default;
        var attachAt = random.Next(Steps);
        for (var step = 0; step < Steps; step++)
        {
            if (step == attachAt)
            {
                replica = attach(scenario.Collection);
            }

            operations[random.Next(operations.Length)](scenario, new(random.Next(Values), random.Next(Values), random.Next(Values * Values)));
        }

        replica ??= attach(scenario.Collection);
        for (var i = scenario.Deferrals.Count - 1; i >= 0; i--)
        {
            scenario.Deferrals[i].Dispose();
        }

        scenario.Deferrals.Clear();
        return replica;
    }

    /// <summary>Opens a deferral, or closes the innermost one.</summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <param name="scenario">The collection and its open deferrals.</param>
    /// <param name="open">Opens a new deferral.</param>
    /// <param name="step">The generated step.</param>
    private static void ToggleDeferral<TCollection>(Scenario<TCollection> scenario, Func<NotificationDeferral> open, Step step)
        where TCollection : class
    {
        if (scenario.Deferrals.Count == 0 || step.C % Divisor == 0)
        {
            scenario.Deferrals.Add(open());
            return;
        }

        scenario.Deferrals[^1].Dispose();
        scenario.Deferrals.RemoveAt(scenario.Deferrals.Count - 1);
    }

    /// <summary>Creates random initial items.</summary>
    /// <param name="random">The random source.</param>
    /// <returns>The items.</returns>
    private static int[] RandomItems(StressRandom random)
    {
        var items = new int[random.Next(Values)];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = random.Next(Values);
        }

        return items;
    }

    /// <summary>Creates random initial entries.</summary>
    /// <param name="random">The random source.</param>
    /// <returns>The entries.</returns>
    private static KeyValuePair<int, int>[] RandomPairs(StressRandom random)
    {
        var pairs = new KeyValuePair<int, int>[random.Next(Values)];
        for (var i = 0; i < pairs.Length; i++)
        {
            pairs[i] = new(random.Next(Values), random.Next(Values));
        }

        return pairs;
    }

    /// <summary>Orders entries by key.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The same array, sorted.</returns>
    private static KeyValuePair<int, int>[] Sorted(KeyValuePair<int, int>[] entries)
    {
        Array.Sort(entries, static (left, right) => left.Key.CompareTo(right.Key));
        return entries;
    }

    /// <summary>Waits for an asynchronously fed replica to equal the list, reporting the seed when it never does.</summary>
    /// <param name="seed">The scenario seed.</param>
    /// <param name="replica">The replica.</param>
    /// <param name="list">The list.</param>
    /// <returns>A task representing the asynchronous wait.</returns>
    private static async Task WaitUntilEqualAsync(int seed, VersionedListReplica<int> replica, QuaternaryList<int> list)
    {
        try
        {
            await TestWaitHelpers.WaitUntilAsync(() => replica.Snapshot().Order().SequenceEqual(list.ToArray().Order()));
        }
        catch (TimeoutException)
        {
            Assert.Fail($"Seed {seed}: replica [{string.Join(',', replica.Snapshot().Order())}] differs from the list [{string.Join(',', list.ToArray().Order())}].");
        }
    }

    /// <summary>Checks that a secondary index returns exactly the items with each key.</summary>
    /// <param name="seed">The scenario seed.</param>
    /// <param name="contents">The collection contents.</param>
    /// <param name="lookup">Reads the index for a key.</param>
    private static void AssertIndexMatches(int seed, int[] contents, Func<int, IEnumerable<int>> lookup)
    {
        for (var key = 0; key < Divisor; key++)
        {
            var expected = contents.Where(value => value % Divisor == key).Order().ToArray();
            var indexed = lookup(key).Order().ToArray();
            if (!indexed.SequenceEqual(expected))
            {
                Assert.Fail($"Seed {seed}: index key {key} holds [{string.Join(',', indexed)}] but the collection has [{string.Join(',', expected)}].");
            }
        }
    }

    /// <summary>The values that drive one generated operation.</summary>
    /// <param name="A">The first value.</param>
    /// <param name="B">The second value.</param>
    /// <param name="C">A larger value for positions and choices.</param>
    private readonly record struct Step(int A, int B, int C);

    /// <summary>A collection under test together with the deferrals the scenario holds open.</summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <param name="Collection">The collection.</param>
    private sealed record Scenario<TCollection>(TCollection Collection)
    {
        /// <summary>Gets the deferrals that are currently open, innermost last.</summary>
        public List<NotificationDeferral> Deferrals { get; } = [];

        /// <summary>Gets a flag that is set once the scenario registered the secondary index.</summary>
        public StrongBox<bool> Indexed { get; } = new();
    }
}
