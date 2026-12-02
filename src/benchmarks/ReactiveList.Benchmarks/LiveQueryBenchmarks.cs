// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Queries;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Signals;

namespace ReactiveList.Benchmarks;

/// <summary>Measures plan creation, view creation and updates to a filtered, ordered window.</summary>
[MemoryDiagnoser]
public class LiveQueryBenchmarks : IDisposable
{
    /// <summary>The size of a batch added to or removed from the source.</summary>
    private const int BatchSize = 16;

    /// <summary>The maximum number of items displayed.</summary>
    private const int WindowSize = 32;

    /// <summary>The number of groups the group views hold.</summary>
    private const int GroupCount = 16;

    /// <summary>Set to one once the benchmark has been disposed.</summary>
    private int _disposed;

    /// <summary>The source being queried.</summary>
    private ReactiveList<int> _source = null!;

    /// <summary>The ordered list the group and slide views follow.</summary>
    private ReactiveList<int> _groupList = null!;

    /// <summary>The sharded list the group and slide views follow.</summary>
    private QuaternaryList<int> _groupSharded = null!;

    /// <summary>The group view over the ordered list.</summary>
    private LiveGroupView<int, int> _listGroups = null!;

    /// <summary>The group view over the sharded list.</summary>
    private LiveGroupView<int, int> _shardedGroups = null!;

    /// <summary>The skip of the window over the ordered list.</summary>
    private Signal<int> _slideListSkip = null!;

    /// <summary>The skip of the window over the sharded list.</summary>
    private Signal<int> _slideShardedSkip = null!;

    /// <summary>The window over the ordered list.</summary>
    private LiveView<int> _slideList = null!;

    /// <summary>The window over the sharded list.</summary>
    private LiveView<int> _slideSharded = null!;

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
        _groupList = [.. Enumerable.Range(0, ItemCount)];
        _groupSharded = new();
        _groupSharded.AddRange(Enumerable.Range(0, ItemCount));
        _listGroups = _groupList.Live.GroupBy(static value => value % GroupCount).ToView(Sequencer.Immediate, 0);
        _shardedGroups = _groupSharded.Live.GroupBy(static value => value % GroupCount).ToView(Sequencer.Immediate, 0);
        _slideListSkip = new();
        _slideShardedSkip = new();
        _slideList = _groupList.Live.OrderBy(static value => value).Skip(_slideListSkip).Take(WindowSize).ToView(Sequencer.Immediate, 0);
        _slideSharded = _groupSharded.Live.OrderBy(static value => value).Skip(_slideShardedSkip).Take(WindowSize).ToView(Sequencer.Immediate, 0);
        _slideListSkip.OnNext(0);
        _slideShardedSkip.OnNext(0);
    }

    /// <summary>Releases the windows, group views, signals and sources.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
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

    /// <summary>Adds then removes one item of an ordered list that a group view follows.</summary>
    /// <returns>The number of groups.</returns>
    [Benchmark]
    public int GroupViewListAddRemove()
    {
        _groupList.Add(ItemCount);
        _groupList.RemoveAt(_groupList.Count - 1);
        return _listGroups.Count;
    }

    /// <summary>Adds then removes one item of a sharded list that a group view follows.</summary>
    /// <returns>The number of groups.</returns>
    [Benchmark]
    public int GroupViewShardedAddRemove()
    {
        _groupSharded.Add(ItemCount);
        _ = _groupSharded.Remove(ItemCount);
        return _shardedGroups.Count;
    }

    /// <summary>Slides a window over an ordered list by one item and back.</summary>
    /// <returns>The number of visible items.</returns>
    [Benchmark]
    public int WindowSlideByOneList()
    {
        _slideListSkip.OnNext(1);
        _slideListSkip.OnNext(0);
        return _slideList.Count;
    }

    /// <summary>Slides a window over an ordered list by a page and back.</summary>
    /// <returns>The number of visible items.</returns>
    [Benchmark]
    public int WindowSlideByPageList()
    {
        _slideListSkip.OnNext(WindowSize);
        _slideListSkip.OnNext(0);
        return _slideList.Count;
    }

    /// <summary>Slides a window over a sharded list by one item and back.</summary>
    /// <returns>The number of visible items.</returns>
    [Benchmark]
    public int WindowSlideByOneSharded()
    {
        _slideShardedSkip.OnNext(1);
        _slideShardedSkip.OnNext(0);
        return _slideSharded.Count;
    }

    /// <summary>Slides a window over a sharded list by a page and back.</summary>
    /// <returns>The number of visible items.</returns>
    [Benchmark]
    public int WindowSlideByPageSharded()
    {
        _slideShardedSkip.OnNext(WindowSize);
        _slideShardedSkip.OnNext(0);
        return _slideSharded.Count;
    }

    /// <summary>Releases the windows, group views, signals and sources.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _slideListSkip.Dispose();
        _slideShardedSkip.Dispose();
        _view.Dispose();
        _source.Dispose();
        _listGroups.Dispose();
        _shardedGroups.Dispose();
        _slideList.Dispose();
        _slideSharded.Dispose();
        _groupList.Dispose();
        _groupSharded.Dispose();
    }
}
