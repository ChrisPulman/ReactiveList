// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures the fixed cost of single-item <see cref="ReactiveList{T}"/> operations when nothing observes the list.</summary>
[MemoryDiagnoser]
public class ReactiveListFloorBenchmarks : IDisposable
{
    /// <summary>Holds the list shared by the steady-state benchmarks.</summary>
    private ReactiveList<int> _list = new();

    /// <summary>Holds a list that already contains one item.</summary>
    private ReactiveList<int> _single = new(1);

    /// <summary>Creates the shared lists.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = new();
        _single = new(1);
    }

    /// <summary>Releases the shared lists.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Benchmarks creating and disposing an empty list.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int Create_Dispose()
    {
        using var list = new ReactiveList<int>();
        return list.Count;
    }

    /// <summary>Benchmarks adding then removing one item.</summary>
    /// <returns>The item count after the removal.</returns>
    [Benchmark]
    public int Add_Remove_Single()
    {
        _list.Add(1);
        _ = _list.Remove(1);
        return _list.Count;
    }

    /// <summary>Benchmarks inserting then removing one item by index.</summary>
    /// <returns>The item count after the removal.</returns>
    [Benchmark]
    public int Insert_RemoveAt_Single()
    {
        _list.Insert(0, 1);
        _list.RemoveAt(0);
        return _list.Count;
    }

    /// <summary>Benchmarks clearing a list that is already empty.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int Clear_Empty()
    {
        _list.Clear();
        return _list.Count;
    }

    /// <summary>Benchmarks reading the count.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Count_Read() => _single.Count;

    /// <summary>Benchmarks reading one item through the indexer.</summary>
    /// <returns>The item.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Indexer_Read() => _single[0];

    /// <summary>Benchmarks replacing one item in place.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int Indexer_Write()
    {
        _single[0] = 1;
        return _single.Count;
    }

    /// <summary>Benchmarks enumerating a one-item list.</summary>
    /// <returns>The sum of the items.</returns>
    [Benchmark]
    public int Enumerate_Single()
    {
        var sum = 0;
        foreach (var item in _single)
        {
            sum += item;
        }

        return sum;
    }

    /// <summary>Benchmarks searching a one-item list.</summary>
    /// <returns>Whether the item was found.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains_Single() => _single.Contains(1);

    /// <summary>Benchmarks finding the index of an item in a one-item list.</summary>
    /// <returns>The index.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf_Single() => _single.IndexOf(1);

    /// <summary>Benchmarks reading the contents as a span.</summary>
    /// <returns>The span length.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int AsSpan_Single() => _single.AsSpan().Length;

    /// <summary>Releases the shared lists.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _list.Dispose();
        _single.Dispose();
    }
}
