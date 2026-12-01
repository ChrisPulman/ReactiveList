// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Core;

namespace ReactiveList.Benchmarks;

/// <summary>Measures <see cref="SecondaryIndex{T, TKey}"/> add, remove and lookup cost.</summary>
[MemoryDiagnoser]
public sealed class SecondaryIndexBenchmarks
{
    /// <summary>The number of distinct keys.</summary>
    private const int KeyCount = 8;

    /// <summary>The key looked up by the lookup benchmarks.</summary>
    private const int ProbeKey = 3;

    /// <summary>The input items.</summary>
    private int[] _data = [];

    /// <summary>The populated index.</summary>
    private SecondaryIndex<int, int> _index = new(static i => i % KeyCount);

    /// <summary>Gets or sets the number of items used by each benchmark.</summary>
    [Params(1, 128, 10_000)]
    public int ItemCount { get; set; }

    /// <summary>Creates the input and a populated index.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _data = new int[ItemCount];
        _index = new(static i => i % KeyCount);
        for (var i = 0; i < ItemCount; i++)
        {
            _data[i] = i;
            _index.OnAdded(i);
        }
    }

    /// <summary>Adds every item to a new index.</summary>
    /// <returns>The number of items added.</returns>
    [Benchmark]
    public int Index_AddAll()
    {
        var index = new SecondaryIndex<int, int>(static i => i % KeyCount);
        for (var i = 0; i < _data.Length; i++)
        {
            index.OnAdded(_data[i]);
        }

        return _data.Length;
    }

    /// <summary>Removes every item from a populated index and restores it.</summary>
    /// <returns>The number of items processed.</returns>
    [Benchmark]
    public int Index_RemoveAllAndRestore()
    {
        for (var i = 0; i < _data.Length; i++)
        {
            _index.OnRemoved(_data[i]);
        }

        for (var i = 0; i < _data.Length; i++)
        {
            _index.OnAdded(_data[i]);
        }

        return _data.Length;
    }

    /// <summary>Looks up one key.</summary>
    /// <returns>The number of items found.</returns>
    [Benchmark]
    public int Index_Lookup()
    {
        var found = 0;
        foreach (var item in _index.Lookup(ProbeKey))
        {
            found += item >= 0 ? 1 : 0;
        }

        return found;
    }

    /// <summary>Checks one item against one key.</summary>
    /// <returns>Whether the item matches.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Index_MatchesKey() => _index.MatchesKey(ProbeKey, ProbeKey);
}
