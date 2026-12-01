// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Queries;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures plan creation, view creation and updates to a filtered, ordered window.</summary>
[MemoryDiagnoser]
public class LiveQueryBenchmarks
{
    /// <summary>The size of a batch added to or removed from the source.</summary>
    private const int BatchSize = 16;

    /// <summary>The maximum number of items displayed.</summary>
    private const int WindowSize = 32;

    /// <summary>The source being queried.</summary>
    private ReactiveList<int> _source = null!;

    /// <summary>The active view used by the mutation workload.</summary>
    private LiveView<int> _view = null!;

    /// <summary>The items added and removed by the mutation workload.</summary>
    private int[] _batch = [];

    /// <summary>Gets or sets the size of the source list.</summary>
    [Params(0, 64, 4_096)]
    public int ItemCount { get; set; }

    /// <summary>Populates the source and opens the live window.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = [.. Enumerable.Range(0, ItemCount)];
        _batch = [.. Enumerable.Range(ItemCount, BatchSize)];
        _view = BuildPlan().ToView(Sequencer.Immediate, 0);
    }

    /// <summary>Releases the window and source.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _view.Dispose();
        _source.Dispose();
    }

    /// <summary>Records a query without creating a subscription.</summary>
    /// <returns>The query plan.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public WindowedLiveQuery<int> BuildPlan() =>
        _source.Live.Where(static value => (value & 1) == 0).OrderByDescending(static value => value).Take(WindowSize);

    /// <summary>Opens and closes one live window.</summary>
    /// <returns>The number of visible items.</returns>
    [Benchmark]
    public int CreateDispose()
    {
        using var view = BuildPlan().ToView(Sequencer.Immediate, 0);
        return view.Count;
    }

    /// <summary>Adds and removes a batch that changes the visible window.</summary>
    /// <returns>The number of visible items after removal.</returns>
    [Benchmark]
    public int BatchAddRemove()
    {
        _source.AddRange(_batch);
        _source.RemoveRange(ItemCount, BatchSize);
        return _view.Count;
    }
}
