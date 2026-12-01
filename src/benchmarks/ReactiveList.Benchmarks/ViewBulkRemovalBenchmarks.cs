// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures the cost of removing a large batch by value from sorted and grouped views.</summary>
[MemoryDiagnoser]
public class ViewBulkRemovalBenchmarks
{
    /// <summary>The number of items in the unchanged source.</summary>
    private const int SourceSize = 4_096;

    /// <summary>The number of items added and removed each time.</summary>
    private const int BatchSize = 1_024;

    /// <summary>The number of groups.</summary>
    private const int GroupCount = 8;

    /// <summary>The source list.</summary>
    private ReactiveList<int> _source = null!;

    /// <summary>The view observing the source.</summary>
    private IDisposable _view = null!;

    /// <summary>The values to append and remove by value.</summary>
    private int[] _batch = [];

    /// <summary>Gets or sets a value indicating whether to use grouping instead of sorting.</summary>
    [Params(false, true)]
    public bool Grouped { get; set; }

    /// <summary>Creates the source and attaches one observer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = [.. Enumerable.Range(0, SourceSize)];
        _batch = [.. Enumerable.Range(SourceSize, BatchSize)];
        _view = Grouped
            ? new GroupedReactiveView<int, int>(_source, static item => item % GroupCount, Sequencer.Immediate, TimeSpan.Zero)
            : new SortedReactiveView<int>(_source, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero);
    }

    /// <summary>Adds a batch and removes its items by value.</summary>
    /// <returns>The source count after removal.</returns>
    [Benchmark]
    public int BatchAddRemoveByValue()
    {
        _source.AddRange(_batch);
        _source.Remove((IEnumerable<int>)_batch);
        return _source.Count;
    }

    /// <summary>Closes the view and its source.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _view.Dispose();
        _source.Dispose();
    }
}
