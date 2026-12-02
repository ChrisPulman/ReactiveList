// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Benchmarks;

/// <summary>Measures quaternary collections with 1,000 to 10,000 items and several threads writing at once.</summary>
[MemoryDiagnoser]
public class QuaternaryContendedBenchmarks : IDisposable
{
    /// <summary>The number of concurrent workers.</summary>
    private const int WorkerCount = 8;

    /// <summary>The number of reads performed per write in the mixed benchmark.</summary>
    private const int ReadsPerWrite = 4;

    /// <summary>The list under test.</summary>
    private QuaternaryList<int> _list = new();

    /// <summary>The dictionary under test.</summary>
    private QuaternaryDictionary<int, int> _dictionary = new();

    /// <summary>Gets or sets the number of items written per iteration.</summary>
    [Params(1_000, 10_000)]
    public int ItemCount { get; set; }

    /// <summary>Creates the collections.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = new();
        _dictionary = new();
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

    /// <summary>Adds items from several threads, then clears the list.</summary>
    /// <returns>The count before clearing.</returns>
    [Benchmark]
    public int List_ParallelAdd_Clear()
    {
        _ = Parallel.For(0, WorkerCount, WriteListSlice);
        var count = _list.Count;
        _list.Clear();
        return count;
    }

    /// <summary>Adds and reads items from several threads, then clears the list.</summary>
    /// <returns>The sum of observed counts.</returns>
    [Benchmark]
    public long List_ParallelMixed_Clear()
    {
        long observed = 0;
        _ = Parallel.For(0, WorkerCount, worker => Interlocked.Add(ref observed, MixedListSlice(worker)));
        _list.Clear();
        return observed;
    }

    /// <summary>Adds entries from several threads, then clears the dictionary.</summary>
    /// <returns>The count before clearing.</returns>
    [Benchmark]
    public int Dictionary_ParallelAdd_Clear()
    {
        _ = Parallel.For(0, WorkerCount, WriteDictionarySlice);
        var count = _dictionary.Count;
        _dictionary.Clear();
        return count;
    }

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
    }

    /// <summary>Gets the number of items each worker writes.</summary>
    /// <returns>The slice size.</returns>
    private int SliceSize() => ItemCount / WorkerCount;

    /// <summary>Adds one worker's slice of items to the list.</summary>
    /// <param name="worker">The worker index.</param>
    private void WriteListSlice(int worker)
    {
        var size = SliceSize();
        var start = worker * size;
        for (var i = 0; i < size; i++)
        {
            _list.Add(start + i);
        }
    }

    /// <summary>Adds one worker's slice of entries to the dictionary.</summary>
    /// <param name="worker">The worker index.</param>
    private void WriteDictionarySlice(int worker)
    {
        var size = SliceSize();
        var start = worker * size;
        for (var i = 0; i < size; i++)
        {
            _dictionary.AddOrUpdate(start + i, i);
        }
    }

    /// <summary>Adds one worker's slice to the list while reading the list between writes.</summary>
    /// <param name="worker">The worker index.</param>
    /// <returns>The sum of the counts the worker observed.</returns>
    private long MixedListSlice(int worker)
    {
        var size = SliceSize();
        var start = worker * size;
        long observed = 0;
        for (var i = 0; i < size; i++)
        {
            _list.Add(start + i);
            for (var read = 0; read < ReadsPerWrite; read++)
            {
                observed += _list.Contains(start + read) ? 1 : 0;
            }
        }

        return observed;
    }
}
