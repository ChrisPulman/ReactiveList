// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Runs generated operations against a <see cref="QuaternaryList{T}"/> and a model list.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class ListModelRun<T>
    where T : notnull
{
    /// <summary>The key modulus used by the int based index selectors.</summary>
    internal const int FirstModulus = 3;

    /// <summary>The key modulus of the second int index.</summary>
    internal const int SecondModulus = 5;

    /// <summary>The name of the first index.</summary>
    private const string FirstIndex = "first";

    /// <summary>The name of the second index.</summary>
    private const string SecondIndex = "second";

    /// <summary>The name of the index added part way through a run.</summary>
    private const string LateIndex = "late";

    /// <summary>The key combination multiplier of the late index.</summary>
    private const int LateMultiplier = 100;

    /// <summary>A key that no generated item produces.</summary>
    private const int AbsentKey = -7;

    /// <summary>The number of argument collection shapes the operations rotate through.</summary>
    private const int ShapeCount = 3;

    /// <summary>The number of items a batch operation carries at most.</summary>
    private const int BatchSizes = 5;

    /// <summary>The divisor that decides whether an edit clears the list.</summary>
    private const int ClearDivisor = 4;

    /// <summary>The smallest modulus a remove-by-predicate operation uses.</summary>
    private const int MinimumRemoveModulus = 2;

    /// <summary>The operation kind that adds one item.</summary>
    private const int AddKind = 0;

    /// <summary>The operation kind that removes one item.</summary>
    private const int RemoveKind = 1;

    /// <summary>The operation kind that adds a range.</summary>
    private const int AddRangeKind = 2;

    /// <summary>The operation kind that removes a range.</summary>
    private const int RemoveRangeKind = 3;

    /// <summary>The operation kind that removes by predicate.</summary>
    private const int RemoveManyKind = 4;

    /// <summary>The operation kind that edits in a batch.</summary>
    private const int EditKind = 5;

    /// <summary>The operation kind that replaces all items.</summary>
    private const int ReplaceAllKind = 6;

    /// <summary>The operation kind that clears the list.</summary>
    private const int ClearKind = 7;

    /// <summary>The operation kind that adds the late index.</summary>
    private const int AddLateIndexKind = 8;

    /// <summary>Creates an item from an identity.</summary>
    private readonly Func<int, T> _make;

    /// <summary>Computes the first index key.</summary>
    private readonly Func<T, int> _firstKey;

    /// <summary>Computes the second index key.</summary>
    private readonly Func<T, int> _secondKey;

    /// <summary>Initializes a new instance of the <see cref="ListModelRun{T}"/> class.</summary>
    /// <param name="make">Creates an item from an identity.</param>
    /// <param name="firstKey">Computes the first index key.</param>
    /// <param name="secondKey">Computes the second index key.</param>
    internal ListModelRun(Func<int, T> make, Func<T, int> firstKey, Func<T, int> secondKey)
    {
        _make = make;
        _firstKey = firstKey;
        _secondKey = secondKey;
    }

    /// <summary>Applies the operations to both the list and the model, checking after each one.</summary>
    /// <param name="operations">The operations to apply.</param>
    internal void Execute(List<FuzzOperation> operations)
    {
        using var list = new QuaternaryList<T>();
        var model = new List<T>();
        list.AddIndex(FirstIndex, _firstKey);
        list.AddIndex(SecondIndex, _secondKey);
        var hasLateIndex = false;

        foreach (var operation in operations)
        {
            hasLateIndex |= Apply(list, model, operation);
            Verify(list, model, hasLateIndex);
        }
    }

    /// <summary>Wraps items in one of several collection shapes the list accepts.</summary>
    /// <param name="operation">The operation choosing the shape.</param>
    /// <param name="items">The items.</param>
    /// <returns>The items as an array, a list, or a lazy sequence.</returns>
    private static IEnumerable<T> AsArgument(FuzzOperation operation, T[] items) =>
        (operation.A % ShapeCount) switch
        {
            0 => items,
            1 => new List<T>(items),
            _ => Enumerable.Select(items, static i => i),
        };

    /// <summary>Checks that keys no item produces return nothing.</summary>
    /// <param name="list">The list under test.</param>
    /// <param name="hasLateIndex">Whether the late index exists.</param>
    private static void VerifyAbsentKeys(QuaternaryList<T> list, bool hasLateIndex)
    {
        FuzzSupport.IsTrue(!list.GetItemsBySecondaryIndex(FirstIndex, AbsentKey).Any(), "absent first key is empty");
        FuzzSupport.IsTrue(!list.GetItemsBySecondaryIndex(SecondIndex, AbsentKey).Any(), "absent second key is empty");
        FuzzSupport.IsTrue(!list.GetItemsBySecondaryIndex("missing", 1).Any(), "unknown index is empty");
        FuzzSupport.IsTrue(!list.GetItemsBySecondaryIndex(FirstIndex, "wrong key type").Any(), "wrong key type is empty");
        if (hasLateIndex)
        {
            FuzzSupport.IsTrue(!list.GetItemsBySecondaryIndex(LateIndex, AbsentKey).Any(), "absent late key is empty");
        }
    }

    /// <summary>Applies one operation to the list and the model.</summary>
    /// <param name="list">The list under test.</param>
    /// <param name="model">The model list.</param>
    /// <param name="operation">The operation to apply.</param>
    /// <returns><see langword="true"/> when the operation added the late index.</returns>
    private bool Apply(QuaternaryList<T> list, List<T> model, FuzzOperation operation)
    {
        if (operation.Kind is RemoveKind or AddKind or > AddLateIndexKind)
        {
            ApplySingle(list, model, operation);
            return false;
        }

        switch (operation.Kind)
        {
            case AddRangeKind:
            {
                list.AddRange(AsArgument(operation, Items(operation)));
                model.AddRange(Items(operation));
                break;
            }

            case RemoveRangeKind:
            {
                list.RemoveRange(AsArgument(operation, Items(operation)));
                foreach (var item in Items(operation))
                {
                    _ = model.Remove(item);
                }

                break;
            }

            case RemoveManyKind:
            {
                RemoveMany(list, model, operation);
                break;
            }

            case EditKind:
            {
                list.Edit(c => Edit(c, operation));
                Edit(model, operation);
                break;
            }

            case ReplaceAllKind:
            {
                list.ReplaceAll(AsArgument(operation, Items(operation)));
                model.Clear();
                model.AddRange(Items(operation));
                break;
            }

            case ClearKind:
            {
                list.Clear();
                model.Clear();
                break;
            }

            case AddLateIndexKind:
            {
                list.AddIndex(LateIndex, i => (_firstKey(i) * LateMultiplier) + _secondKey(i));
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds or removes one item in the list and the model.</summary>
    /// <param name="list">The list under test.</param>
    /// <param name="model">The model list.</param>
    /// <param name="operation">The operation to apply.</param>
    private void ApplySingle(QuaternaryList<T> list, List<T> model, FuzzOperation operation)
    {
        if (operation.Kind != RemoveKind)
        {
            var id = operation.Kind == AddKind ? operation.A : operation.B;
            list.Add(_make(id));
            model.Add(_make(id));
            return;
        }

        FuzzSupport.AreEqual(list.Remove(_make(operation.A)), model.Remove(_make(operation.A)), "Remove result");
    }

    /// <summary>Removes items by key predicate from the list and the model.</summary>
    /// <param name="list">The list under test.</param>
    /// <param name="model">The model list.</param>
    /// <param name="operation">The operation choosing the predicate.</param>
    private void RemoveMany(QuaternaryList<T> list, List<T> model, FuzzOperation operation)
    {
        var modulus = (operation.B % FirstModulus) + MinimumRemoveModulus;
        var remainder = operation.A % modulus;
        var expectedRemoved = model.RemoveAll(i => _secondKey(i) % modulus == remainder);
        FuzzSupport.AreEqual(list.RemoveMany(i => _secondKey(i) % modulus == remainder), expectedRemoved, "RemoveMany count");
    }

    /// <summary>Applies the edit operation to a collection.</summary>
    /// <param name="collection">The collection to edit.</param>
    /// <param name="operation">The operation describing the edit.</param>
    private void Edit(ICollection<T> collection, FuzzOperation operation)
    {
        collection.Add(_make(operation.A));
        _ = collection.Remove(_make(operation.B));
        if (operation.C % ClearDivisor == 0)
        {
            collection.Clear();
        }

        collection.Add(_make(operation.C));
        collection.Add(_make(operation.C));
    }

    /// <summary>Creates the items an operation carries.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The generated items, which may contain duplicates.</returns>
    private T[] Items(FuzzOperation operation)
    {
        var count = operation.C % BatchSizes;
        var items = new T[count];
        for (var i = 0; i < count; i++)
        {
            items[i] = _make(i % ShapeCount == 0 ? operation.A : operation.B);
        }

        return items;
    }

    /// <summary>Checks every observable aspect of the list against the model.</summary>
    /// <param name="list">The list under test.</param>
    /// <param name="model">The model list.</param>
    /// <param name="hasLateIndex">Whether the late index exists.</param>
    private void Verify(QuaternaryList<T> list, List<T> model, bool hasLateIndex)
    {
        FuzzSupport.AreEqual(list.Count, model.Count, "Count");
        FuzzSupport.SameMultiset(list.Snapshot(), model, "Snapshot");
        FuzzSupport.SameMultiset(list.ToArray(), model, "ToArray");
        FuzzSupport.SameMultiset(list, model, "enumeration");

        var copy = new T[model.Count + ShapeCount - 1];
        list.CopyTo(copy, 1);
        FuzzSupport.SameMultiset(copy.AsSpan(1, model.Count).ToArray(), model, "CopyTo");

        var byIndexer = new List<T>(model.Count);
        for (var i = 0; i < list.Count; i++)
        {
            byIndexer.Add(list[i]);
        }

        FuzzSupport.SameMultiset(byIndexer, model, "indexer");

        for (var id = 0; id < FuzzSupport.Universe; id++)
        {
            var item = _make(id);
            FuzzSupport.AreEqual(list.Contains(item), model.Contains(item), $"Contains {item}");
            VerifyIndexes(list, model, item, hasLateIndex);
        }

        VerifyAbsentKeys(list, hasLateIndex);
    }

    /// <summary>Checks the index lookups for the key of one item.</summary>
    /// <param name="list">The list under test.</param>
    /// <param name="model">The model list.</param>
    /// <param name="item">The item whose keys are queried.</param>
    /// <param name="hasLateIndex">Whether the late index exists.</param>
    private void VerifyIndexes(QuaternaryList<T> list, List<T> model, T item, bool hasLateIndex)
    {
        var first = _firstKey(item);
        var second = _secondKey(item);
        FuzzSupport.SameMultiset(
            list.GetItemsBySecondaryIndex(FirstIndex, first),
            model.Where(i => _firstKey(i) == first),
            $"first index {first}");
        FuzzSupport.SameMultiset(
            list.GetItemsBySecondaryIndex(SecondIndex, second),
            model.Where(i => _secondKey(i) == second),
            $"second index {second}");
        FuzzSupport.IsTrue(list.ItemMatchesSecondaryIndex(FirstIndex, item, first), "item matches its own first key");
        FuzzSupport.IsTrue(!list.ItemMatchesSecondaryIndex(FirstIndex, item, first + 1), "item does not match another first key");

        if (!hasLateIndex)
        {
            return;
        }

        var late = (first * LateMultiplier) + second;
        FuzzSupport.SameMultiset(
            list.GetItemsBySecondaryIndex(LateIndex, late),
            model.Where(i => (_firstKey(i) * LateMultiplier) + _secondKey(i) == late),
            $"late index {late}");
    }
}
