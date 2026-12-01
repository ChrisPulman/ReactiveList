// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Verifies a secondary index view applies a dictionary upsert incrementally instead of rebuilding itself.</summary>
public sealed class SecondaryIndexUpsertTests
{
    /// <summary>The name of the parity index.</summary>
    private const string IndexName = "parity";

    /// <summary>The index key the views select.</summary>
    private const int OddKey = 1;

    /// <summary>The number of changes raised once the second upsert was applied.</summary>
    private const int AfterRemove = 2;

    /// <summary>An odd value that replaces another odd value.</summary>
    private const int OtherOdd = 5;

    /// <summary>An even value that removes an entry from the odd view.</summary>
    private const int Even = 4;

    /// <summary>An odd value that returns an entry to the odd view.</summary>
    private const int OddAgain = 7;

    /// <summary>The number of divisions of the value space by the index.</summary>
    private const int IndexKeyCount = 2;

    /// <summary>The number of generated cases.</summary>
    private const int Iterations = 200;

    /// <summary>The longest generated sequence of upserts.</summary>
    private const int MaxUpserts = 40;

    /// <summary>The exclusive upper bound of generated keys.</summary>
    private const int KeyRange = 6;

    /// <summary>The exclusive upper bound of generated values.</summary>
    private const int ValueRange = 20;

    /// <summary>The entries the dictionary starts with, two values under the odd key.</summary>
    private static readonly KeyValuePair<int, int>[] Initial = [new(1, 1), new(2, 3)];

    /// <summary>The actions expected from an odd value replaced by another odd value, an odd value replaced by an even one and the reverse.</summary>
    private static readonly NotifyCollectionChangedAction[] ExpectedActions =
    [
        NotifyCollectionChangedAction.Replace,
        NotifyCollectionChangedAction.Remove,
        NotifyCollectionChangedAction.Add,
    ];

    /// <summary>Upserts that keep, drop and regain a value raise a replace, a remove and an add, never a reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Upsert_ChangingMembership_RaisesIncrementalChanges()
    {
        using var dictionary = CreateDictionary();
        using var view = dictionary.CreateViewBySecondaryIndex(IndexName, OddKey, Sequencer.Immediate, 0);
        var actions = new List<NotifyCollectionChangedAction>();
        var count = 0;
        ((INotifyCollectionChanged)view.Items).CollectionChanged += (_, args) =>
        {
            lock (actions)
            {
                actions.Add(args.Action);
            }

            _ = Interlocked.Increment(ref count);
        };

        // The source delivers on its own thread, so each change is awaited before the next one is made.
        dictionary.AddOrUpdate(1, OtherOdd);
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref count) == 1);
        dictionary.AddOrUpdate(1, Even);
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref count) == AfterRemove);
        dictionary.AddOrUpdate(1, OddAgain);
        await TestWaitHelpers.WaitUntilAsync(() => Volatile.Read(ref count) == ExpectedActions.Length);

        await Assert.That(actions).IsEquivalentTo(ExpectedActions, CollectionOrdering.Matching);
        await Assert.That(ViewFuzzSupport.Sorted(view.Items)).IsEquivalentTo(ViewFuzzSupport.Sorted(Model(dictionary)), CollectionOrdering.Matching);
    }

    /// <summary>A view follows any sequence of upserts and never raises a reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Upserts_Fuzz_ConvergeWithoutReset() =>
        Check.SampleAsync(
            Gen.Select(Gen.Int[0, KeyRange - 1], Gen.Int[0, ValueRange - 1]).Array[0, MaxUpserts],
            RunAsync,
            iter: Iterations,
            threads: 1);

    /// <summary>Applies the upserts to a dictionary watched by a view and checks the view.</summary>
    /// <param name="upserts">The key and value pairs to write.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task RunAsync((int Key, int Value)[] upserts)
    {
        using var dictionary = CreateDictionary();
        using var view = dictionary.CreateViewBySecondaryIndex(IndexName, OddKey, Sequencer.Immediate, 0);
        var resets = 0;
        ((INotifyCollectionChanged)view.Items).CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Reset)
            {
                _ = Interlocked.Increment(ref resets);
            }
        };

        foreach (var (key, value) in upserts)
        {
            dictionary.AddOrUpdate(key, value);
        }

        var expected = ViewFuzzSupport.Sorted(Model(dictionary));
        await TestWaitHelpers.WaitUntilAsync(() => ViewFuzzSupport.Sorted(view.Items).AsSpan().SequenceEqual(expected));

        await Assert.That(Volatile.Read(ref resets)).IsEqualTo(0);
    }

    /// <summary>Creates a dictionary indexed by value parity.</summary>
    /// <returns>The dictionary.</returns>
    private static QuaternaryDictionary<int, int> CreateDictionary()
    {
        var dictionary = new QuaternaryDictionary<int, int>();
        dictionary.AddValueIndex(IndexName, static value => value % IndexKeyCount);
        dictionary.AddRange(Initial);
        return dictionary;
    }

    /// <summary>Gets the values whose index key is the odd key.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <returns>The matching values.</returns>
    private static int[] Model(QuaternaryDictionary<int, int> dictionary) =>
        [.. dictionary.ToArray().Where(static entry => entry.Value % IndexKeyCount != 0).Select(static entry => entry.Value)];
}
