// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Runs generated operations against a <see cref="SecondaryIndex{T, TKey}"/> and a multiset model.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class IndexModelRun<T>
    where T : notnull
{
    /// <summary>The key modulus of the test index.</summary>
    internal const int KeyModulus = 3;

    /// <summary>The operation kind that removes an item.</summary>
    private const int RemoveKind = 1;

    /// <summary>The operation kind that updates an item.</summary>
    private const int UpdateKind = 2;

    /// <summary>The operation kind that clears the index.</summary>
    private const int ClearKind = 3;

    /// <summary>Creates an item from an identity.</summary>
    private readonly Func<int, T> _make;

    /// <summary>Computes the index key.</summary>
    private readonly Func<T, int> _key;

    /// <summary>Initializes a new instance of the <see cref="IndexModelRun{T}"/> class.</summary>
    /// <param name="make">Creates an item from an identity.</param>
    /// <param name="key">Computes the index key.</param>
    internal IndexModelRun(Func<int, T> make, Func<T, int> key)
    {
        _make = make;
        _key = key;
    }

    /// <summary>Applies the operations to both the index and the model, checking after each one.</summary>
    /// <param name="operations">The operations to apply.</param>
    internal void Execute(List<FuzzOperation> operations)
    {
        var index = new SecondaryIndex<T, int>(_key);
        var model = new List<T>();
        foreach (var operation in operations)
        {
            Apply(index, model, operation);
            Verify(index, model);
        }
    }

    /// <summary>Applies one operation to the index and the model.</summary>
    /// <param name="index">The index under test.</param>
    /// <param name="model">The model multiset.</param>
    /// <param name="operation">The operation to apply.</param>
    private void Apply(SecondaryIndex<T, int> index, List<T> model, FuzzOperation operation)
    {
        var first = _make(operation.A);
        var second = _make(operation.B);
        switch (operation.Kind)
        {
            case RemoveKind:
            {
                index.OnRemoved(first);
                _ = model.Remove(first);
                break;
            }

            case UpdateKind:
            {
                index.OnUpdated(first, second);
                _ = model.Remove(first);
                model.Add(second);
                break;
            }

            case ClearKind:
            {
                index.Clear();
                model.Clear();
                break;
            }

            default:
            {
                index.OnAdded(first);
                model.Add(first);
                break;
            }
        }
    }

    /// <summary>Checks the lookup for every key and the key matching.</summary>
    /// <param name="index">The index under test.</param>
    /// <param name="model">The model multiset.</param>
    private void Verify(SecondaryIndex<T, int> index, List<T> model)
    {
        for (var id = 0; id < FuzzSupport.Universe; id++)
        {
            var key = _key(_make(id));
            FuzzSupport.SameMultiset(index.Lookup(key), model.Where(i => _key(i) == key), $"lookup {key}");
            FuzzSupport.IsTrue(index.MatchesKey(_make(id), key), "item matches its key");
            FuzzSupport.IsTrue(!index.MatchesKey(_make(id), "not an int"), "item does not match a key of the wrong type");
        }
    }
}
