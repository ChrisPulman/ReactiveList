// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Runs generated operations against a <see cref="QuaternaryDictionary{TKey, TValue}"/> and a model dictionary.</summary>
/// <typeparam name="TKey">The key type.</typeparam>
internal sealed class DictionaryModelRun<TKey>
    where TKey : notnull
{
    /// <summary>The key modulus of the first value index.</summary>
    internal const int FirstModulus = 3;

    /// <summary>The name of the first value index.</summary>
    private const string FirstIndex = "first";

    /// <summary>The name of the second value index.</summary>
    private const string SecondIndex = "second";

    /// <summary>The name of the value index added part way through a run.</summary>
    private const string LateIndex = "late";

    /// <summary>The key modulus of the second value index.</summary>
    private const int SecondModulus = 5;

    /// <summary>The key combination multiplier of the late index.</summary>
    private const int LateMultiplier = 100;

    /// <summary>A value index key that no generated value produces.</summary>
    private const int AbsentKey = -7;

    /// <summary>The number of argument collection shapes the operations rotate through.</summary>
    private const int ShapeCount = 3;

    /// <summary>The divisor that decides whether an edit clears the dictionary.</summary>
    private const int ClearDivisor = 4;

    /// <summary>The smallest modulus a remove-by-predicate operation uses.</summary>
    private const int MinimumRemoveModulus = 2;

    /// <summary>The operation kind that adds a new key and throws for an existing one.</summary>
    private const int AddKind = 0;

    /// <summary>The operation kind that tries to add a key.</summary>
    private const int TryAddKind = 1;

    /// <summary>The operation kind that adds or updates a key.</summary>
    private const int AddOrUpdateKind = 2;

    /// <summary>The operation kind that sets through the indexer.</summary>
    private const int IndexerSetKind = 3;

    /// <summary>The operation kind that removes a key.</summary>
    private const int RemoveKind = 4;

    /// <summary>The operation kind that removes a key and value pair.</summary>
    private const int RemovePairKind = 5;

    /// <summary>The operation kind that adds a batch.</summary>
    private const int AddRangeKind = 6;

    /// <summary>The operation kind that removes a batch of keys.</summary>
    private const int RemoveKeysKind = 7;

    /// <summary>The operation kind that removes by predicate.</summary>
    private const int RemoveManyKind = 8;

    /// <summary>The operation kind that edits in a batch.</summary>
    private const int EditKind = 9;

    /// <summary>The operation kind that clears the dictionary.</summary>
    private const int ClearKind = 10;

    /// <summary>The operation kind that adds the late value index.</summary>
    private const int AddLateIndexKind = 11;

    /// <summary>Creates a key from an identity.</summary>
    private readonly Func<int, TKey> _make;

    /// <summary>Initializes a new instance of the <see cref="DictionaryModelRun{TKey}"/> class.</summary>
    /// <param name="make">Creates a key from an identity.</param>
    internal DictionaryModelRun(Func<int, TKey> make) => _make = make;

    /// <summary>Applies the operations to both the dictionary and the model, checking after each one.</summary>
    /// <param name="operations">The operations to apply.</param>
    internal void Execute(List<FuzzOperation> operations)
    {
        using var dictionary = new QuaternaryDictionary<TKey, int>();
        var model = new Dictionary<TKey, int>();
        dictionary.AddValueIndex(FirstIndex, static v => v % FirstModulus);
        dictionary.AddValueIndex(SecondIndex, static v => v % SecondModulus);
        var hasLateIndex = false;

        foreach (var operation in operations)
        {
            hasLateIndex |= Apply(dictionary, model, operation);
            Verify(dictionary, model, hasLateIndex);
        }
    }

    /// <summary>Runs two actions and checks they throw the same exception type, or both succeed.</summary>
    /// <param name="actual">The action on the collection under test.</param>
    /// <param name="expected">The action on the model.</param>
    /// <param name="what">A description of the operation.</param>
    private static void SameOutcome(Action actual, Action expected, string what)
    {
        var actualType = Capture(actual);
        var expectedType = Capture(expected);
        FuzzSupport.AreEqual(actualType, expectedType, $"{what} exception");
    }

    /// <summary>Runs an action and reports the type of any exception it throws.</summary>
    /// <param name="action">The action to run.</param>
    /// <returns>The exception type name, or an empty string when none was thrown.</returns>
    private static string Capture(Action action)
    {
        try
        {
            action();
            return string.Empty;
        }
        catch (ArgumentException)
        {
            return nameof(ArgumentException);
        }
    }

    /// <summary>Applies the edit operation to a dictionary.</summary>
    /// <param name="target">The dictionary to edit.</param>
    /// <param name="key">The first key.</param>
    /// <param name="other">The second key.</param>
    /// <param name="third">The third key.</param>
    /// <param name="operation">The operation describing the edit.</param>
    private static void Edit(IDictionary<TKey, int> target, TKey key, TKey other, TKey third, FuzzOperation operation)
    {
        target[key] = operation.B;
        _ = target.Remove(other);
        _ = Capture(() => target.Add(third, operation.A));
        if (operation.C % ClearDivisor == 0)
        {
            target.Clear();
        }

        target[third] = operation.A;
    }

    /// <summary>Removes a batch with a repeated key from the dictionary and the model.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="operation">The operation choosing the collection shape.</param>
    /// <param name="key">The first key.</param>
    /// <param name="other">The second key.</param>
    private static void RemoveKeys(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, FuzzOperation operation, TKey key, TKey other)
    {
        var keys = new[] { key, other, key };
        dictionary.RemoveKeys(operation.C % ShapeCount == 0 ? keys : new List<TKey>(keys));
        foreach (var k in keys)
        {
            _ = model.Remove(k);
        }
    }

    /// <summary>Removes entries by value predicate from the dictionary and the model.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="operation">The operation choosing the predicate.</param>
    private static void RemoveMany(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, FuzzOperation operation)
    {
        var modulus = (operation.B % FirstModulus) + MinimumRemoveModulus;
        var remainder = operation.A % modulus;
        var expected = new List<TKey>();
        foreach (var pair in model)
        {
            if (pair.Value % modulus == remainder)
            {
                expected.Add(pair.Key);
            }
        }

        foreach (var k in expected)
        {
            _ = model.Remove(k);
        }

        FuzzSupport.AreEqual(dictionary.RemoveMany(p => p.Value % modulus == remainder), expected.Count, "RemoveMany count");
    }

    /// <summary>Wraps pairs in one of several collection shapes the dictionary accepts.</summary>
    /// <param name="operation">The operation choosing the shape.</param>
    /// <param name="pairs">The pairs.</param>
    /// <returns>The pairs as an array, a list, or a lazy sequence.</returns>
    private static IEnumerable<KeyValuePair<TKey, int>> Argument(FuzzOperation operation, KeyValuePair<TKey, int>[] pairs) =>
        (operation.A % ShapeCount) switch
        {
            0 => pairs,
            1 => new List<KeyValuePair<TKey, int>>(pairs),
            _ => Enumerable.Select(pairs, static p => p),
        };

    /// <summary>Adds a batch with a repeated key to the dictionary and the model.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="operation">The operation choosing the collection shape.</param>
    /// <param name="key">The first key.</param>
    /// <param name="other">The second key.</param>
    private static void AddRange(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, FuzzOperation operation, TKey key, TKey other)
    {
        KeyValuePair<TKey, int>[] pairs =
        [
            new(key, operation.B),
            new(other, operation.C),
            new(key, operation.C),
        ];
        dictionary.AddRange(Argument(operation, pairs));
        foreach (var pair in pairs)
        {
            model[pair.Key] = pair.Value;
        }
    }

    /// <summary>Applies one single-entry operation to the dictionary and the model.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="operation">The operation to apply.</param>
    /// <param name="key">The key the operation targets.</param>
    private static void ApplySingle(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, FuzzOperation operation, TKey key)
    {
        switch (operation.Kind)
        {
            case AddKind:
            {
                SameOutcome(() => dictionary.Add(key, operation.B), () => model.Add(key, operation.B), "Add");
                break;
            }

            case TryAddKind:
            {
                FuzzSupport.AreEqual(dictionary.TryAdd(key, operation.B), model.TryAdd(key, operation.B), "TryAdd");
                break;
            }

            case AddOrUpdateKind:
            {
                dictionary.AddOrUpdate(key, operation.B);
                model[key] = operation.B;
                break;
            }

            case IndexerSetKind:
            {
                dictionary[key] = operation.C;
                model[key] = operation.C;
                break;
            }

            case RemoveKind:
            {
                FuzzSupport.AreEqual(dictionary.Remove(key), model.Remove(key), "Remove");
                break;
            }

            default:
            {
                var pair = new KeyValuePair<TKey, int>(key, operation.B);
                FuzzSupport.AreEqual(dictionary.Remove(pair), ((ICollection<KeyValuePair<TKey, int>>)model).Remove(pair), "Remove pair");
                break;
            }
        }
    }

    /// <summary>Checks the lookups for one key.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="key">The key to query.</param>
    private static void VerifyKey(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, TKey key)
    {
        var found = model.TryGetValue(key, out var expected);
        FuzzSupport.AreEqual(dictionary.TryGetValue(key, out var actual), found, $"TryGetValue {key}");
        FuzzSupport.AreEqual(actual, found ? expected : 0, $"TryGetValue value {key}");
        FuzzSupport.AreEqual(dictionary.ContainsKey(key), found, $"ContainsKey {key}");
        FuzzSupport.AreEqual(dictionary.Lookup(key).HasValue, found, $"Lookup {key}");
        FuzzSupport.AreEqual(dictionary.Contains(new(key, expected)), found, $"Contains pair {key}");
    }

    /// <summary>Checks the value index lookups for the keys of one value.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="value">The value whose index keys are queried.</param>
    /// <param name="hasLateIndex">Whether the late index exists.</param>
    private static void VerifyValueIndexes(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, int value, bool hasLateIndex)
    {
        var first = value % FirstModulus;
        var second = value % SecondModulus;
        FuzzSupport.SameMultiset(
            dictionary.GetValuesBySecondaryIndex(FirstIndex, first),
            model.Values.Where(v => v % FirstModulus == first),
            $"first value index {first}");
        FuzzSupport.SameMultiset(
            dictionary.GetValuesBySecondaryIndex(SecondIndex, second),
            model.Values.Where(v => v % SecondModulus == second),
            $"second value index {second}");
        FuzzSupport.IsTrue(dictionary.ValueMatchesSecondaryIndex(FirstIndex, value, first), "value matches its own key");
        if (!hasLateIndex)
        {
            return;
        }

        var late = (first * LateMultiplier) + second;
        FuzzSupport.SameMultiset(
            dictionary.GetValuesBySecondaryIndex(LateIndex, late),
            model.Values.Where(v => (((v % FirstModulus) * LateMultiplier) + (v % SecondModulus)) == late),
            $"late value index {late}");
    }

    /// <summary>Applies one operation to the dictionary and the model.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="operation">The operation to apply.</param>
    /// <returns><see langword="true"/> when the operation added the late index.</returns>
    private bool Apply(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, FuzzOperation operation)
    {
        var key = _make(operation.A);
        var other = _make(operation.B);
        if (operation.Kind <= RemovePairKind)
        {
            ApplySingle(dictionary, model, operation, key);
            return false;
        }

        switch (operation.Kind)
        {
            case AddRangeKind:
            {
                AddRange(dictionary, model, operation, key, other);
                break;
            }

            case RemoveKeysKind:
            {
                RemoveKeys(dictionary, model, operation, key, other);
                break;
            }

            case RemoveManyKind:
            {
                RemoveMany(dictionary, model, operation);
                break;
            }

            case EditKind:
            {
                var third = _make(operation.C);
                dictionary.Edit(d => Edit(d, key, other, third, operation));
                Edit(model, key, other, third, operation);
                break;
            }

            case ClearKind:
            {
                dictionary.Clear();
                model.Clear();
                break;
            }

            case AddLateIndexKind:
            {
                dictionary.AddValueIndex(LateIndex, static v => ((v % FirstModulus) * LateMultiplier) + (v % SecondModulus));
                return true;
            }

            default:
            {
                dictionary.AddOrUpdate(other, operation.C);
                model[other] = operation.C;
                break;
            }
        }

        return false;
    }

    /// <summary>Checks every observable aspect of the dictionary against the model.</summary>
    /// <param name="dictionary">The dictionary under test.</param>
    /// <param name="model">The model dictionary.</param>
    /// <param name="hasLateIndex">Whether the late index exists.</param>
    private void Verify(QuaternaryDictionary<TKey, int> dictionary, Dictionary<TKey, int> model, bool hasLateIndex)
    {
        FuzzSupport.AreEqual(dictionary.Count, model.Count, "Count");
        FuzzSupport.SameMultiset(dictionary, model, "enumeration");
        FuzzSupport.SameMultiset(dictionary.ToArray(), model, "ToArray");
        FuzzSupport.SameMultiset(dictionary.Keys, model.Keys, "Keys");
        FuzzSupport.SameMultiset(dictionary.Values, model.Values, "Values");

        var copy = new KeyValuePair<TKey, int>[model.Count + ShapeCount - 1];
        dictionary.CopyTo(copy, 1);
        FuzzSupport.SameMultiset(copy.AsSpan(1, model.Count).ToArray(), model, "CopyTo");

        for (var id = 0; id < FuzzSupport.Universe; id++)
        {
            VerifyKey(dictionary, model, _make(id));
            VerifyValueIndexes(dictionary, model, id, hasLateIndex);
        }

        FuzzSupport.IsTrue(!dictionary.GetValuesBySecondaryIndex(FirstIndex, AbsentKey).Any(), "absent first key is empty");
        FuzzSupport.IsTrue(!dictionary.GetValuesBySecondaryIndex("missing", 1).Any(), "unknown index is empty");
    }
}
