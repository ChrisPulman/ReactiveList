// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives.Signals;

namespace ReactiveList.Benchmarks;

/// <summary>
/// Measures a view over a <see cref="ReactiveList{T}"/> at three sizes: a fixed-cost floor of one item, an interactive
/// list of 64 items and a bulk list of 4096 items.
/// </summary>
[MemoryDiagnoser]
public abstract class ReactiveViewBenchmarkBase : IDisposable
{
    /// <summary>The number of items added and removed by the batch benchmark.</summary>
    private const int BatchSize = 16;

    /// <summary>The number of groups items fall into.</summary>
    private const int GroupCount = 8;

    /// <summary>The source list the view observes.</summary>
    private readonly ReactiveList<int> _list = [];

    /// <summary>Supplies the filter to views that follow a filter observable.</summary>
    private readonly BehaviorSignal<Func<int, bool>> _filters = new(IsEven);

    /// <summary>The items added by the batch benchmark.</summary>
    private readonly int[] _batch = new int[BatchSize];

    /// <summary>The view under test.</summary>
    private IDisposable? _view;

    /// <summary>The next value a single-item benchmark adds.</summary>
    private int _next;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Gets or sets the number of items the source holds.</summary>
    [Params(1, 64, 4_096)]
    public int ItemCount { get; set; }

    /// <summary>Gets the filter observable.</summary>
    protected BehaviorSignal<Func<int, bool>> Filters => _filters;

    /// <summary>Fills the source and builds the view.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
        }

        for (var i = 0; i < _batch.Length; i++)
        {
            _batch[i] = ItemCount + i;
        }

        _next = ItemCount + BatchSize;
        _view = CreateView(_list);
    }

    /// <summary>Releases the view and the source.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <summary>Adds one item and removes it again, which sends one single-item notification each way.</summary>
    /// <returns>The source count.</returns>
    [Benchmark]
    public int SingleAddRemove()
    {
        _list.Add(_next);
        _list.RemoveAt(_list.Count - 1);
        return _list.Count;
    }

    /// <summary>Adds a batch and removes it again, which sends one batch notification each way.</summary>
    /// <returns>The source count.</returns>
    [Benchmark]
    public int BatchAddRemove()
    {
        _list.AddRange(_batch);
        _list.RemoveRange(_list.Count - BatchSize, BatchSize);
        return _list.Count;
    }

    /// <summary>Creates and disposes a view over the populated source.</summary>
    /// <returns>The source count.</returns>
    [Benchmark]
    public int CreateDispose()
    {
        using var view = CreateView(_list);
        return _list.Count;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Gets whether an item passes the shared filter.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> for even items.</returns>
    protected static bool IsEven(int item) => (item & 1) == 0;

    /// <summary>Gets the group an item falls into.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The group key.</returns>
    protected static int GroupOf(int item) => item % GroupCount;

    /// <summary>Releases the view and the source.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _view?.Dispose();
        _filters.Dispose();
        _list.Dispose();
    }

    /// <summary>Creates the view under test.</summary>
    /// <param name="source">The source to observe.</param>
    /// <returns>The view.</returns>
    protected abstract IDisposable CreateView(ReactiveList<int> source);
}
