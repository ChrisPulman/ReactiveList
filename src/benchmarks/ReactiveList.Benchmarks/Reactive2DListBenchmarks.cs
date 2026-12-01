// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures adding, removing and flattening rows of a <see cref="Reactive2DList{T}"/>.</summary>
[MemoryDiagnoser]
public class Reactive2DListBenchmarks : IDisposable
{
    /// <summary>The number of items in each row.</summary>
    private const int RowSize = 4;

    /// <summary>The offset of the second item in a row.</summary>
    private const int Second = 1;

    /// <summary>The offset of the third item in a row.</summary>
    private const int Third = 2;

    /// <summary>The offset of the fourth item in a row.</summary>
    private const int Fourth = 3;

    /// <summary>The first item of the spare row.</summary>
    private const int SpareFirst = 1;

    /// <summary>The second item of the spare row.</summary>
    private const int SpareSecond = 2;

    /// <summary>Holds the list under test.</summary>
    private Reactive2DList<int> _list = [];

    /// <summary>Holds the row that is added and removed.</summary>
    private ReactiveList<int> _row = new();

    /// <summary>Gets or sets the number of rows in the list.</summary>
    [Params(0, 16, 128)]
    public int Rows { get; set; }

    /// <summary>Creates a populated list.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var rows = new ReactiveList<int>[Rows];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new([i, i + Second, i + Third, i + Fourth]);
        }

        _list = new(rows);
        _row = new([SpareFirst, SpareSecond, RowSize]);
    }

    /// <summary>Releases the list.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <summary>Adds a row and removes it again.</summary>
    [Benchmark]
    public void Add_Remove_Row()
    {
        _list.Add(_row);
        _ = _list.Remove(_row);
    }

    /// <summary>Flattens every row.</summary>
    /// <returns>The number of flattened items.</returns>
    [Benchmark]
    public int Flatten()
    {
        var count = 0;
        foreach (var item in _list.Flatten())
        {
            count += item & 1;
        }

        return count;
    }

    /// <summary>Counts the items in every row.</summary>
    /// <returns>The total count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int TotalCount() => _list.TotalCount();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the lists.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _list.Dispose();
        _row.Dispose();
    }
}
