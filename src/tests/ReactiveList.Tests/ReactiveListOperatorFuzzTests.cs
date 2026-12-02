// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>CsCheck tests that compare the change-set and cache-notification operators with plain LINQ computations over the same input.</summary>
public class ReactiveListOperatorFuzzTests
{
    /// <summary>The largest item value; a small range keeps duplicates frequent.</summary>
    private const int MaxValue = 9;

    /// <summary>The largest generated array length.</summary>
    private const int MaxLength = 8;

    /// <summary>The number of random inputs per test.</summary>
    private const int Iterations = 250;

    /// <summary>The number of CsCheck worker threads; one keeps runs repeatable per seed.</summary>
    private const int Threads = 1;

    /// <summary>The number of reasons the generator can pick (add, remove, update, move and refresh).</summary>
    private const int ReasonCount = 5;

    /// <summary>The divisor of the grouping key and of the even predicate.</summary>
    private const int Divisor = 3;

    /// <summary>The operation kind that adds one item.</summary>
    private const int AddOperation = 0;

    /// <summary>The operation kind that removes one item.</summary>
    private const int RemoveOperation = 1;

    /// <summary>The operation kind that replaces one item.</summary>
    private const int UpdateOperation = 2;

    /// <summary>The operation kind that adds two items.</summary>
    private const int AddRangeOperation = 3;

    /// <summary>The operation kind that removes items by predicate.</summary>
    private const int RemoveManyOperation = 4;

    /// <summary>The operation kind that replaces the whole contents.</summary>
    private const int ReplaceAllOperation = 5;

    /// <summary>The divisor that defines even values.</summary>
    private const int Even = 2;

    /// <summary>The number of list operations the generator can pick.</summary>
    private const int OperationCount = 7;

    /// <summary>The generator for one change description.</summary>
    private static readonly Gen<ChangeSpec> Spec =
        Gen.Select(Gen.Int[0, ReasonCount - 1], Gen.Int[0, MaxValue], Gen.Int[0, MaxValue], static (reason, value, other) => new ChangeSpec((ChangeReason)reason, value, other));

    /// <summary>The generator for a stream of change sets.</summary>
    private static readonly Gen<ChangeSpec[][]> Batches = Spec.Array[0, MaxLength].Array[0, MaxLength];

    /// <summary>The generator for operations applied to a list.</summary>
    private static readonly Gen<ListOperation[]> Operations =
        Gen.Select(Gen.Int[0, OperationCount - 1], Gen.Int[0, MaxValue], Gen.Int[0, MaxValue], static (kind, a, b) => new ListOperation(kind, a, b)).Array[0, MaxLength * 2];

    /// <summary>The generator for initial list contents.</summary>
    private static readonly Gen<int[]> Initial = Gen.Int[0, MaxValue].Array[0, MaxLength];

    /// <summary>Checks that <c>WhereChanges</c> keeps exactly the changes the predicate accepts, in order.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task WhereChanges_MatchesLinq()
    {
        Batches.Sample(
            static batches => Flatten(Run(batches, static source => source.WhereChanges(static change => change.Current % Divisor == 0)))
                .SequenceEqual(Flatten(ToSets(batches)).Where(static change => change.Current % Divisor == 0)),
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that <c>WhereReason</c> keeps exactly the changes with that reason.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task WhereReason_MatchesLinq()
    {
        Batches.Sample(
            static batches => Flatten(Run(batches, static source => source.WhereReason(ChangeReason.Update)))
                .SequenceEqual(Flatten(ToSets(batches)).Where(static change => change.Reason == ChangeReason.Update)),
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that the value-projecting <c>SelectChanges</c> maps current and previous items and keeps the metadata.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task SelectChanges_Items_MatchesLinq()
    {
        Batches.Sample(
            static batches => Flatten(Run(batches, static source => source.SelectChanges(static value => value * Divisor)))
                .SequenceEqual(Flatten(ToSets(batches)).Select(static change => new Change<int>(
                    change.Reason,
                    change.Current * Divisor,
                    change.Previous * Divisor,
                    change.CurrentIndex,
                    change.PreviousIndex))),
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that the change-projecting <c>SelectChanges</c> flattens to one result per change.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task SelectChanges_Changes_MatchesLinq()
    {
        Batches.Sample(
            static batches =>
            {
                var results = new List<int>();
                var source = new Signal<ChangeSet<int>>();
                using var subscription = source.SelectChanges(static change => change.Current + (int)change.Reason).Subscribe(results.Add);
                foreach (var set in ToSets(batches))
                {
                    source.OnNext(set);
                }

                return results.SequenceEqual(Flatten(ToSets(batches)).Select(static change => change.Current + (int)change.Reason));
            },
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that <c>OnAdd</c>, <c>OnRemove</c>, <c>OnUpdate</c> and <c>OnMove</c> match LINQ filters of the same changes.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task ReasonShortcuts_MatchLinq()
    {
        Batches.Sample(AreReasonShortcutsCorrect, iter: Iterations, threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that <c>GroupingByChanges</c> gives, for each change set, the same groups and members as LINQ.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task GroupingByChanges_MatchesLinq()
    {
        Batches.Sample(AreGroupingsCorrect, iter: Iterations, threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that <c>GroupByChanges</c> routes every item to the group of its key in arrival order.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task GroupByChanges_MatchesLinq()
    {
        Batches.Sample(AreGroupsCorrect, iter: Iterations, threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that <c>SortBy</c> stably orders each change set by key.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task SortBy_MatchesStableLinqOrder()
    {
        Batches.Sample(
            static batches =>
            {
                var sets = Run(batches, static source => source.SortBy(static value => value % Divisor));
                var expected = ToSets(batches).Select(static set => set.OrderBy(static change => change.Current % Divisor).ToArray()).ToArray();
                return sets.Count == expected.Length && sets.Zip(expected, static (actual, order) => actual.SequenceEqual(order)).All(static same => same);
            },
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that replaying the filtered stream of a real list leaves exactly the matching items, whatever mutations ran.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task FilterDynamic_ReplayMatchesLinqOverFinalContents()
    {
        Gen.Select(Initial, Operations).Sample(
            static input => IsFilteredReplayCorrect(input.Item1, input.Item2),
            iter: Iterations,
            threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Feeds the batches through an operator and collects its output.</summary>
    /// <typeparam name="TResult">The output item type.</typeparam>
    /// <param name="batches">The input batches.</param>
    /// <param name="operatorFactory">Builds the operator under test from the source.</param>
    /// <returns>The emitted values.</returns>
    private static List<TResult> Run<TResult>(ChangeSpec[][] batches, Func<IObservable<ChangeSet<int>>, IObservable<TResult>> operatorFactory)
    {
        var results = new List<TResult>();
        using var source = new Signal<ChangeSet<int>>();
        using var subscription = operatorFactory(source).Subscribe(results.Add);
        foreach (var set in ToSets(batches))
        {
            source.OnNext(set);
        }

        return results;
    }

    /// <summary>Converts the generated descriptions to change sets, skipping empty ones as a real source never emits them.</summary>
    /// <param name="batches">The descriptions.</param>
    /// <returns>The change sets.</returns>
    private static List<ChangeSet<int>> ToSets(ChangeSpec[][] batches)
    {
        var sets = new List<ChangeSet<int>>();
        foreach (var batch in batches)
        {
            if (batch.Length == 0)
            {
                continue;
            }

            var changes = new Change<int>[batch.Length];
            for (var i = 0; i < batch.Length; i++)
            {
                changes[i] = new(batch[i].Reason, batch[i].Value, batch[i].Other, i, i + 1);
            }

            sets.Add(new(changes));
        }

        return sets;
    }

    /// <summary>Flattens change sets to their changes.</summary>
    /// <param name="sets">The change sets.</param>
    /// <returns>All changes in order.</returns>
    private static List<Change<int>> Flatten(IEnumerable<ChangeSet<int>> sets)
    {
        var all = new List<Change<int>>();
        foreach (var set in sets)
        {
            for (var i = 0; i < set.Count; i++)
            {
                all.Add(set[i]);
            }
        }

        return all;
    }

    /// <summary>Checks the four reason shortcut operators against LINQ.</summary>
    /// <param name="batches">The input batches.</param>
    /// <returns><see langword="true"/> when all four agree.</returns>
    private static bool AreReasonShortcutsCorrect(ChangeSpec[][] batches)
    {
        var all = Flatten(ToSets(batches));
        var adds = Run(batches, static source => source.OnAdd());
        var removes = Run(batches, static source => source.OnRemove());
        var updates = Run(batches, static source => source.OnUpdate());
        var moves = Run(batches, static source => source.OnMove());

        return adds.SequenceEqual(all.Where(static c => c.Reason == ChangeReason.Add).Select(static c => c.Current))
            && removes.SequenceEqual(all.Where(static c => c.Reason == ChangeReason.Remove).Select(static c => c.Current))
            && updates.SequenceEqual(all.Where(static c => c.Reason == ChangeReason.Update).Select(static c => (c.Previous, c.Current)))
            && moves.SequenceEqual(all.Where(static c => c.Reason == ChangeReason.Move).Select(static c => (c.Current, c.PreviousIndex, c.CurrentIndex)));
    }

    /// <summary>Checks <c>GroupingByChanges</c> against LINQ for every change set.</summary>
    /// <param name="batches">The input batches.</param>
    /// <returns><see langword="true"/> when every change set is grouped as LINQ would.</returns>
    private static bool AreGroupingsCorrect(ChangeSpec[][] batches)
    {
        var sets = ToSets(batches);
        var actual = new List<List<(int Key, Change<int>[] Members)>>();
        var source = new Signal<ChangeSet<int>>();
        using var subscription = source.GroupingByChanges(static value => value % Divisor).Subscribe(grouping =>
        {
            actual[^1].Add((grouping.Key, [.. grouping]));
        });

        foreach (var set in sets)
        {
            actual.Add([]);
            source.OnNext(set);
        }

        for (var i = 0; i < sets.Count; i++)
        {
            var expected = Flatten([sets[i]]).GroupBy(static c => c.Current % Divisor).ToDictionary(static g => g.Key, static g => g.ToArray());
            if (actual[i].Count != expected.Count)
            {
                return false;
            }

            foreach (var (key, members) in actual[i])
            {
                if (!expected.TryGetValue(key, out var wanted) || !members.SequenceEqual(wanted))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks <c>GroupByChanges</c> against LINQ over all emitted items.</summary>
    /// <param name="batches">The input batches.</param>
    /// <returns><see langword="true"/> when each group received exactly its key's items in order.</returns>
    private static bool AreGroupsCorrect(ChangeSpec[][] batches)
    {
        var groups = new Dictionary<int, List<int>>();
        var source = new Signal<ChangeSet<int>>();
        using var subscription = source.GroupByChanges(static value => value % Divisor).Subscribe(group =>
        {
            var members = new List<int>();
            groups[group.Key] = members;
            _ = group.Subscribe(members.Add);
        });

        var sets = ToSets(batches);
        foreach (var set in sets)
        {
            source.OnNext(set);
        }

        var expected = Flatten(sets).GroupBy(static c => c.Current % Divisor).ToDictionary(static g => g.Key, static g => g.Select(static c => c.Current).ToArray());
        return groups.Count == expected.Count
            && expected.All(pair => groups.TryGetValue(pair.Key, out var members) && members.SequenceEqual(pair.Value));
    }

    /// <summary>Applies operations to a list while its dynamically filtered stream is replayed onto a shadow collection, then compares with LINQ.</summary>
    /// <param name="initial">The initial list contents.</param>
    /// <param name="operations">The operations to apply.</param>
    /// <returns><see langword="true"/> when the replay equals the matching items of the final contents.</returns>
    private static bool IsFilteredReplayCorrect(int[] initial, ListOperation[] operations)
    {
        using var list = new ReactiveList<int>(initial);
        using var filters = new BehaviorSignal<Func<int, bool>>(IsEven);
        var shadow = initial.Where(IsEven).ToList();
        using var subscription = list.Stream.FilterDynamic(filters).Subscribe(notification => Replay(shadow, notification));

        foreach (var operation in operations)
        {
            Apply(list, operation);
        }

        return shadow.Order().SequenceEqual(list.ToArray().Where(IsEven).Order());
    }

    /// <summary>Tests whether a value is even.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value is even.</returns>
    private static bool IsEven(int value) => value % Even == 0;

    /// <summary>Applies one operation to the list, ignoring invalid arguments.</summary>
    /// <param name="list">The list.</param>
    /// <param name="operation">The operation.</param>
    private static void Apply(ReactiveList<int> list, ListOperation operation)
    {
        switch (operation.Kind)
        {
            case AddOperation:
            {
                list.Add(operation.A);
                break;
            }

            case RemoveOperation:
            {
                _ = list.Remove(operation.A);
                break;
            }

            case UpdateOperation:
            {
                list.Update(operation.A, operation.B);
                break;
            }

            case AddRangeOperation:
            {
                list.AddRange([operation.A, operation.B]);
                break;
            }

            case RemoveManyOperation:
            {
                _ = list.RemoveMany(value => value % Divisor == operation.A % Divisor);
                break;
            }

            case ReplaceAllOperation:
            {
                list.ReplaceAll([operation.A, operation.B, operation.A]);
                break;
            }

            default:
            {
                list.Clear();
                break;
            }
        }
    }

    /// <summary>Replays one notification onto a shadow collection that tracks membership only.</summary>
    /// <param name="shadow">The shadow collection.</param>
    /// <param name="notification">The notification.</param>
    private static void Replay(List<int> shadow, CacheNotify<int> notification)
    {
        switch (notification.Action)
        {
            case CacheAction.Added:
            {
                shadow.Add(notification.Item);
                break;
            }

            case CacheAction.Removed:
            {
                RemoveOne(shadow, notification.Item);
                break;
            }

            case CacheAction.Updated:
            {
                RemoveOne(shadow, notification.Previous);
                shadow.Add(notification.Item);
                break;
            }

            case CacheAction.Cleared:
            {
                shadow.Clear();
                break;
            }

            case CacheAction.BatchAdded:
            {
                ReplayBatch(shadow, notification.Batch!, add: true);
                break;
            }

            case CacheAction.BatchRemoved:
            {
                ReplayBatch(shadow, notification.Batch!, add: false);
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Replays the items of a batch.</summary>
    /// <param name="shadow">The shadow collection.</param>
    /// <param name="batch">The batch.</param>
    /// <param name="add">Whether the items are added or removed.</param>
    private static void ReplayBatch(List<int> shadow, PooledBatch<int> batch, bool add)
    {
        for (var i = 0; i < batch.Count; i++)
        {
            if (add)
            {
                shadow.Add(batch.Items[i]);
            }
            else
            {
                RemoveOne(shadow, batch.Items[i]);
            }
        }
    }

    /// <summary>Removes one occurrence of a value when present.</summary>
    /// <param name="shadow">The shadow collection.</param>
    /// <param name="value">The value.</param>
    private static void RemoveOne(List<int> shadow, int value)
    {
        var index = shadow.IndexOf(value);
        if (index >= 0)
        {
            shadow.RemoveAt(index);
        }
    }

    /// <summary>Describes one generated change.</summary>
    /// <param name="Reason">The change reason.</param>
    /// <param name="Value">The current item.</param>
    /// <param name="Other">The previous item.</param>
    private readonly record struct ChangeSpec(ChangeReason Reason, int Value, int Other);

    /// <summary>Describes one generated list operation.</summary>
    /// <param name="Kind">The operation kind.</param>
    /// <param name="A">The first argument.</param>
    /// <param name="B">The second argument.</param>
    private readonly record struct ListOperation(int Kind, int A, int B);
}
