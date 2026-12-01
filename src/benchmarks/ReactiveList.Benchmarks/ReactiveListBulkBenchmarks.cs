// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures bulk <see cref="ReactiveList{T}"/> operations and concurrent access at large sizes.</summary>
[MemoryDiagnoser]
public class ReactiveListBulkBenchmarks : IDisposable
{
    /// <summary>Selects every second value.</summary>
    private const int ParityDivisor = 2;

    /// <summary>The number of concurrent readers in the contended benchmark.</summary>
    private const int ReaderCount = 2;

    /// <summary>Holds the prepared values.</summary>
    private int[] _data = [];

    /// <summary>Holds the even values removed by the bulk-remove benchmark.</summary>
    private int[] _evens = [];

    /// <summary>Holds a populated list for the read benchmarks.</summary>
    private ReactiveList<int> _list = new();

    /// <summary>Gets or sets the number of items.</summary>
    [Params(1_000, 10_000)]
    public int Count { get; set; }

    /// <summary>Prepares the values and the read list.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _data = new int[Count];
        var evens = new List<int>();
        for (var i = 0; i < _data.Length; i++)
        {
            _data[i] = i;
            if (i % ParityDivisor == 0)
            {
                evens.Add(i);
            }
        }

        _evens = [.. evens];
        _list = new(_data);
    }

    /// <summary>Releases the read list.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Benchmarks building a list from values with no observers.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int AddRange_NoObservers()
    {
        using var list = new ReactiveList<int>();
        list.AddRange(_data);
        return list.Count;
    }

    /// <summary>Benchmarks removing every even value with a predicate.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int RemoveMany_Predicate()
    {
        using var list = new ReactiveList<int>(_data);
        _ = list.RemoveMany(static value => value % ParityDivisor == 0);
        return list.Count;
    }

    /// <summary>Benchmarks removing every even value by value.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int Remove_Enumerable()
    {
        using var list = new ReactiveList<int>(_data);
        list.Remove(_evens);
        return list.Count;
    }

    /// <summary>Benchmarks replacing all contents.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int ReplaceAll_NoObservers()
    {
        using var list = new ReactiveList<int>(_data);
        list.ReplaceAll(_evens);
        return list.Count;
    }

    /// <summary>Benchmarks clearing a populated list.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int Clear_Populated()
    {
        using var list = new ReactiveList<int>(_data);
        list.Clear();
        return list.Count;
    }

    /// <summary>Benchmarks a batch edit that clears the list.</summary>
    /// <returns>The item count.</returns>
    [Benchmark]
    public int Edit_Clear()
    {
        using var list = new ReactiveList<int>(_data);
        list.Edit(static editor => editor.Clear());
        return list.Count;
    }

    /// <summary>Benchmarks enumerating the populated list.</summary>
    /// <returns>The sum of the items.</returns>
    [Benchmark]
    public int Enumerate()
    {
        var sum = 0;
        foreach (var item in _list)
        {
            sum += item;
        }

        return sum;
    }

    /// <summary>Benchmarks reading the contents as a span.</summary>
    /// <returns>The sum of the items.</returns>
    [Benchmark]
    public int AsSpan_Sum()
    {
        var sum = 0;
        foreach (var item in _list.AsSpan())
        {
            sum += item;
        }

        return sum;
    }

    /// <summary>Benchmarks copying the contents to a new array.</summary>
    /// <returns>The array length.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToArray_Populated() => _list.ToArray().Length;

    /// <summary>Benchmarks readers racing one writer on the same list.</summary>
    /// <returns>The sum of the reader results.</returns>
    [Benchmark]
    public int Contended_Readers_Writer()
    {
        var list = _list;
        var total = 0;
        _ = Parallel.For(0, ReaderCount + 1, i =>
        {
            if (i == 0)
            {
                list.Add(-1);
                _ = list.Remove(-1);
                return;
            }

            _ = Interlocked.Add(ref total, list.Count + list[0]);
        });
        return total;
    }

    /// <summary>Releases the read list.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _list.Dispose();
        }
    }
}
