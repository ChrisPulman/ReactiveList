// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures range operations on a <see cref="ReactiveList{T}"/> whose <see cref="ReactiveList{T}.Items"/> mirror is active and whose history mirrors are not.</summary>
[MemoryDiagnoser]
public class ReactiveListMirrorBenchmarks : IDisposable
{
    /// <summary>Divides the count to get the size of a batch.</summary>
    private const int HalfDivisor = 2;

    /// <summary>Holds the list under test.</summary>
    private ReactiveList<int> _list = new();

    /// <summary>Holds every item the list starts with.</summary>
    private int[] _all = [];

    /// <summary>Holds the items inserted and removed by the benchmarks.</summary>
    private int[] _half = [];

    /// <summary>Gets or sets the number of items in the list.</summary>
    [Params(16, 128, 1_000)]
    public int Count { get; set; }

    /// <summary>Creates a populated list and starts its items mirror.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var data = new int[Count];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = i;
        }

        _all = data;
        _list = new(data);
        _half = data[..(Count / HalfDivisor)];
        _ = _list.Items;
    }

    /// <summary>Releases the list.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Benchmarks removing and re-inserting half of the items with the mirror active.</summary>
    /// <returns>The mirror count.</returns>
    [Benchmark]
    public int RemoveRange_InsertRange_Mirror()
    {
        _list.RemoveRange(0, _half.Length);
        _list.InsertRange(0, _half);
        return _list.Items.Count;
    }

    /// <summary>Benchmarks replacing the whole contents with the mirror active.</summary>
    /// <returns>The mirror count.</returns>
    [Benchmark]
    public int ReplaceAll_Mirror()
    {
        _list.ReplaceAll(_half);
        _list.ReplaceAll(_all);
        return _list.Items.Count;
    }

    /// <summary>Benchmarks a single add and remove with the mirror active.</summary>
    /// <returns>The mirror count.</returns>
    [Benchmark]
    public int Add_Remove_Mirror()
    {
        _list.Add(-1);
        _ = _list.Remove(-1);
        return _list.Items.Count;
    }

    /// <summary>Releases the list.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _list.Dispose();
    }
}
