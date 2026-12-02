// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>Model-based fuzz tests for the secondary index views, including the public factory methods.</summary>
public sealed class SecondaryIndexViewFuzzTests
{
    /// <summary>The number of generated cases per immediate property.</summary>
    private const int Iterations = 120;

    /// <summary>The number of generated cases per throttled property.</summary>
    private const int ThrottledIterations = 25;

    /// <summary>The longest generated mutation sequence.</summary>
    private const int MaxOps = 25;

    /// <summary>The coalescing window for throttled cases, in milliseconds.</summary>
    private const int ThrottleMilliseconds = 5;

    /// <summary>The number of distinct secondary index keys.</summary>
    private const int IndexKeyCount = 3;

    /// <summary>The name of the secondary index.</summary>
    private const string IndexName = "bucket";

    /// <summary>The index key the single key views follow.</summary>
    private const int SingleKey = 1;

    /// <summary>The index key set of the multi key views.</summary>
    private static readonly int[] KeySet = [0, 2];

    /// <summary>A dynamic list view follows both source mutations and key changes when applied immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicSecondaryIndexListView_Immediate_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => DynamicListAsync(initial, ops, TimeSpan.Zero, Sequencer.Immediate),
            iter: Iterations,
            threads: 1);

    /// <summary>A dynamic list view converges when a throttle window coalesces changes on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicSecondaryIndexListView_Throttled_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => DynamicListAsync(initial, ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default),
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>The public single key list factory yields a view that matches the indexed source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ListFactory_SingleKey_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = CreateList(initial);
                using var view = list.CreateViewBySecondaryIndex(IndexName, SingleKey, Sequencer.Immediate, 0);
                ApplyAll(list, ops);
                await ViewFuzzSupport.SettleAsync(() => SameItems(view.Items, Model(list, [SingleKey])));
            },
            iter: Iterations,
            threads: 1);

    /// <summary>The public multi key list factory yields a view that matches the indexed source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ListFactory_MultiKey_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var list = CreateList(initial);
                using var view = list.CreateViewBySecondaryIndex(IndexName, KeySet, Sequencer.Immediate, 0);
                ApplyAll(list, ops);
                await ViewFuzzSupport.SettleAsync(() => SameItems(view.Items, Model(list, KeySet)));
            },
            iter: Iterations,
            threads: 1);

    /// <summary>A dictionary single key view holds the values the index lists, when applied immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task SecondaryIndexDictionaryView_Immediate_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => DictionaryValuesAsync(initial, ops, TimeSpan.Zero, Sequencer.Immediate),
            iter: Iterations,
            threads: 1);

    /// <summary>A dictionary single key view converges when a throttle window coalesces changes on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task SecondaryIndexDictionaryView_Throttled_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => DictionaryValuesAsync(initial, ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default),
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>A dynamic dictionary view follows both source mutations and key changes when applied immediately.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicSecondaryIndexDictionaryView_Immediate_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => DynamicDictionaryAsync(initial, ops, TimeSpan.Zero, Sequencer.Immediate),
            iter: Iterations,
            threads: 1);

    /// <summary>A dynamic dictionary view converges when a throttle window coalesces changes on a background scheduler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DynamicSecondaryIndexDictionaryView_Throttled_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static (initial, ops) => DynamicDictionaryAsync(initial, ops, TimeSpan.FromMilliseconds(ThrottleMilliseconds), ReactiveListScheduler.Default),
            iter: ThrottledIterations,
            threads: 1);

    /// <summary>The public dictionary factory yields entries that match the indexed source.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DictionaryFactory_ConvergesToIndexedSource() =>
        Check.SampleAsync(
            Gen.Select(ViewFuzzSupport.InitialGen, ViewFuzzSupport.OpsGen(MaxOps)),
            static async (initial, ops) =>
            {
                using var dictionary = CreateDictionary(initial);
                using var view = QuaternaryExtensions.CreateViewBySecondaryIndex(dictionary, IndexName, SingleKey, Sequencer.Immediate, 0);
                ApplyAll(dictionary, ops);
                await ViewFuzzSupport.SettleAsync(() => SameEntries(view.Items, EntryModel(dictionary, [SingleKey])));
            },
            iter: Iterations,
            threads: 1);

    /// <summary>Creates an indexed list holding the initial items.</summary>
    /// <param name="initial">The initial items.</param>
    /// <returns>The list.</returns>
    private static QuaternaryList<int> CreateList(int[] initial)
    {
        var list = new QuaternaryList<int>();
        list.AddIndex(IndexName, static item => item % IndexKeyCount);
        list.AddRange(initial);
        return list;
    }

    /// <summary>Creates an indexed dictionary holding the initial items under their own keys.</summary>
    /// <param name="initial">The initial items.</param>
    /// <returns>The dictionary.</returns>
    private static QuaternaryDictionary<int, int> CreateDictionary(int[] initial)
    {
        var dictionary = new QuaternaryDictionary<int, int>();
        dictionary.AddValueIndex(IndexName, static value => value % IndexKeyCount);
        foreach (var item in initial)
        {
            dictionary.AddOrUpdate(item % ViewFuzzSupport.KeyRange, item);
        }

        return dictionary;
    }

    /// <summary>Applies every mutation to a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="ops">The mutations.</param>
    private static void ApplyAll(QuaternaryList<int> list, ViewFuzzOp[] ops)
    {
        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(list, op);
        }
    }

    /// <summary>Applies every mutation to a dictionary.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="ops">The mutations.</param>
    private static void ApplyAll(QuaternaryDictionary<int, int> dictionary, ViewFuzzOp[] ops)
    {
        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(dictionary, op);
        }
    }

    /// <summary>Gets the key set a key change operation selects.</summary>
    /// <param name="op">The operation.</param>
    /// <returns>Zero to two keys.</returns>
    private static int[] KeysFor(ViewFuzzOp op)
    {
        var first = op.A % IndexKeyCount;
        return (op.B % IndexKeyCount) switch
        {
            0 => [],
            1 => [first],
            _ => [first, (first + 1) % IndexKeyCount],
        };
    }

    /// <summary>Gets the list items whose index key is in the key set.</summary>
    /// <param name="list">The list.</param>
    /// <param name="keys">The key set.</param>
    /// <returns>The matching items.</returns>
    private static int[] Model(QuaternaryList<int> list, int[] keys) =>
        [.. list.ToArray().Where(item => Array.IndexOf(keys, item % IndexKeyCount) >= 0)];

    /// <summary>Gets the dictionary values whose index key is in the key set.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="keys">The key set.</param>
    /// <returns>The matching values.</returns>
    private static int[] ValueModel(QuaternaryDictionary<int, int> dictionary, int[] keys) =>
        [.. dictionary.ToArray().Where(entry => Array.IndexOf(keys, entry.Value % IndexKeyCount) >= 0).Select(static entry => entry.Value)];

    /// <summary>Gets the dictionary entries whose value's index key is in the key set.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="keys">The key set.</param>
    /// <returns>The matching entries.</returns>
    private static KeyValuePair<int, int>[] EntryModel(QuaternaryDictionary<int, int> dictionary, int[] keys) =>
        [.. dictionary.ToArray().Where(entry => Array.IndexOf(keys, entry.Value % IndexKeyCount) >= 0)];

    /// <summary>Compares a view collection with the expected items, ignoring order.</summary>
    /// <param name="view">The view collection.</param>
    /// <param name="expected">The expected items.</param>
    /// <returns><see langword="true"/> when they hold the same items.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SameItems(IReadOnlyList<int> view, int[] expected) =>
        ViewFuzzSupport.Sorted(view).AsSpan().SequenceEqual(ViewFuzzSupport.Sorted(expected));

    /// <summary>Compares view entries with the expected entries, ignoring order.</summary>
    /// <param name="view">The view collection.</param>
    /// <param name="expected">The expected entries.</param>
    /// <returns><see langword="true"/> when they hold the same entries.</returns>
    private static bool SameEntries(IReadOnlyList<KeyValuePair<int, int>> view, KeyValuePair<int, int>[] expected)
    {
        var actual = CopyEntries(view);
        Array.Sort(actual, CompareEntries);
        Array.Sort(expected, CompareEntries);
        return actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Copies a view collection of entries that a scheduler thread may still be changing.</summary>
    /// <param name="view">The view collection.</param>
    /// <returns>The copy.</returns>
    private static KeyValuePair<int, int>[] CopyEntries(IReadOnlyList<KeyValuePair<int, int>> view)
    {
        for (var attempt = 0; attempt < ViewFuzzSupport.CopyAttempts; attempt++)
        {
            try
            {
                var copy = new KeyValuePair<int, int>[view.Count];
                for (var i = 0; i < copy.Length; i++)
                {
                    copy[i] = view[i];
                }

                return copy;
            }
            catch (ArgumentOutOfRangeException)
            {
                // The collection shrank during the copy.
            }
        }

        return [];
    }

    /// <summary>Orders entries by key and then value.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns>The comparison result.</returns>
    private static int CompareEntries(KeyValuePair<int, int> left, KeyValuePair<int, int> right) =>
        left.Key != right.Key ? left.Key.CompareTo(right.Key) : left.Value.CompareTo(right.Value);

    /// <summary>Runs a dynamic list view case.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task DynamicListAsync(int[] initial, ViewFuzzOp[] ops, TimeSpan throttle, ISequencer scheduler)
    {
        using var list = CreateList(initial);
        var keys = new[] { SingleKey };
        using var keySignal = new BehaviorSignal<int[]>(keys);
        using var view = new DynamicSecondaryIndexReactiveView<int, int>(list, IndexName, keySignal, scheduler, throttle);

        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(list, op);
            if (op.B % IndexKeyCount != 0)
            {
                continue;
            }

            keys = KeysFor(op);
            keySignal.OnNext(keys);
        }

        var finalKeys = keys;
        await ViewFuzzSupport.SettleAsync(() => SameItems(view.Items, Model(list, finalKeys)));
    }

    /// <summary>Runs a dictionary single key view case.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task DictionaryValuesAsync(int[] initial, ViewFuzzOp[] ops, TimeSpan throttle, ISequencer scheduler)
    {
        using var dictionary = CreateDictionary(initial);
        using var view = SecondaryIndexReactiveView<int, int>.Create(dictionary, IndexName, SingleKey, scheduler, throttle);
        ApplyAll(dictionary, ops);
        await ViewFuzzSupport.SettleAsync(() => SameItems(view.Items, ValueModel(dictionary, [SingleKey])));
    }

    /// <summary>Runs a dynamic dictionary view case.</summary>
    /// <param name="initial">The initial items.</param>
    /// <param name="ops">The mutations.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="scheduler">The scheduler that applies view changes.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task DynamicDictionaryAsync(int[] initial, ViewFuzzOp[] ops, TimeSpan throttle, ISequencer scheduler)
    {
        using var dictionary = CreateDictionary(initial);
        var keys = new[] { SingleKey };
        using var keySignal = new BehaviorSignal<int[]>(keys);
        using var view = DynamicSecondaryIndexDictionaryReactiveView<int, int>.Create(dictionary, IndexName, keySignal, scheduler, throttle);

        foreach (var op in ops)
        {
            ViewFuzzSupport.Apply(dictionary, op);
            if (op.B % IndexKeyCount != 0)
            {
                continue;
            }

            keys = KeysFor(op);
            keySignal.OnNext(keys);
        }

        var finalKeys = keys;
        await ViewFuzzSupport.SettleAsync(() => SameEntries(view.Items, EntryModel(dictionary, finalKeys)));
    }
}
