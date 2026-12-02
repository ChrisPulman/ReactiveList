// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures the per-call cost of quaternary collections with zero or one item and no observers.</summary>
[MemoryDiagnoser]
public class QuaternaryFixedCostBenchmarks : IDisposable
{
    /// <summary>The number of key buckets used by the indexed list.</summary>
    private const int IndexBuckets = 2;

    /// <summary>The item added and removed by single-item benchmarks.</summary>
    private const int Probe = 7;

    /// <summary>The key used by dictionary benchmarks.</summary>
    private const int ProbeKey = 3;

    /// <summary>The list under test.</summary>
    private QuaternaryList<int> _list = new();

    /// <summary>The dictionary under test.</summary>
    private QuaternaryDictionary<int, int> _dictionary = new();

    /// <summary>The list holding a secondary index.</summary>
    private QuaternaryList<int> _indexedList = new();

    /// <summary>Gets or sets the number of items present before each operation.</summary>
    [Params(0, 1)]
    public int ItemCount { get; set; }

    /// <summary>Creates the collections with <see cref="ItemCount"/> items.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = new();
        _dictionary = new();
        _indexedList = new();
        _indexedList.AddIndex("Mod", static i => i % IndexBuckets);
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
            _dictionary.Add(i, i);
            _indexedList.Add(i);
        }
    }

    /// <summary>Releases the collections.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Adds then removes one list item.</summary>
    /// <returns>The resulting count.</returns>
    [Benchmark]
    public int List_AddRemove()
    {
        _list.Add(Probe);
        _ = _list.Remove(Probe);
        return _list.Count;
    }

    /// <summary>Adds then removes one list item while an index is registered.</summary>
    /// <returns>The resulting count.</returns>
    [Benchmark]
    public int IndexedList_AddRemove()
    {
        _indexedList.Add(Probe);
        _ = _indexedList.Remove(Probe);
        return _indexedList.Count;
    }

    /// <summary>Checks whether the list contains an item.</summary>
    /// <returns>Whether the item is present.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool List_Contains() => _list.Contains(Probe);

    /// <summary>Reads the list count.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int List_Count() => _list.Count;

    /// <summary>Adds an empty range to the list.</summary>
    /// <returns>The resulting count.</returns>
    [Benchmark]
    public int List_AddRangeEmpty()
    {
        _list.AddRange([]);
        return _list.Count;
    }

    /// <summary>Clears the list when it is already empty or holds one item that is restored.</summary>
    /// <returns>The resulting count.</returns>
    [Benchmark]
    public int List_ClearAndRestore()
    {
        _list.Clear();
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
        }

        return _list.Count;
    }

    /// <summary>Copies the list to an array.</summary>
    /// <returns>The array length.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int List_ToArray() => _list.ToArray().Length;

    /// <summary>Enumerates the list.</summary>
    /// <returns>The sum of the items.</returns>
    [Benchmark]
    public int List_Enumerate()
    {
        var sum = 0;
        foreach (var item in _list)
        {
            sum += item;
        }

        return sum;
    }

    /// <summary>Adds then removes one dictionary entry.</summary>
    /// <returns>The resulting count.</returns>
    [Benchmark]
    public int Dictionary_AddRemove()
    {
        _ = _dictionary.TryAdd(ProbeKey + ItemCount, Probe);
        _ = _dictionary.Remove(ProbeKey + ItemCount);
        return _dictionary.Count;
    }

    /// <summary>Looks up one dictionary key.</summary>
    /// <returns>Whether the key is present.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Dictionary_TryGetValue() => _dictionary.TryGetValue(ProbeKey, out _);

    /// <summary>Releases the collections.</summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _list.Dispose();
        _dictionary.Dispose();
        _indexedList.Dispose();
    }
}
