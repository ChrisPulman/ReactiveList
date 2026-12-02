// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Signals;

namespace ReactiveList.Benchmarks;

/// <summary>
/// Measures each view over a <see cref="ReactiveList{T}"/> at three sizes: a fixed-cost floor of one item, an interactive
/// list of 64 items and a bulk list of 4096 items.
/// </summary>
[MemoryDiagnoser]
public class ReactiveViewBenchmarks
{
    /// <summary>The number of items added and removed by the batch benchmark.</summary>
    private const int BatchSize = 16;

    /// <summary>The number of groups items fall into.</summary>
    private const int GroupCount = 8;

    /// <summary>The items added by the batch benchmark.</summary>
    private readonly int[] _batch = new int[BatchSize];

    /// <summary>The source list the view observes.</summary>
    private ReactiveList<int> _list = null!;

    /// <summary>Supplies the filter to views that follow a filter observable, and is released with the list.</summary>
    private IObservable<Func<int, bool>> _filters = null!;

    /// <summary>The view under test.</summary>
    private IDisposable? _view;

    /// <summary>The next value a single-item benchmark adds.</summary>
    private int _next;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>The view kinds under test.</summary>
    public enum ViewKind
    {
        /// <summary>A view built by the list extension.</summary>
        Source = 0,

        /// <summary>A filtered view built through the source interface.</summary>
        Filtered = 1,

        /// <summary>A sorted view.</summary>
        Sorted = 2,

        /// <summary>A grouped view.</summary>
        Grouped = 3,

        /// <summary>A filtered view that follows a filter observable.</summary>
        DynamicFiltered = 4,

        /// <summary>A view that follows a filter observable.</summary>
        Dynamic = 5,
    }

    /// <summary>Gets or sets the view kind.</summary>
    [Params(ViewKind.Source, ViewKind.Filtered, ViewKind.Sorted, ViewKind.Grouped, ViewKind.DynamicFiltered, ViewKind.Dynamic)]
    public ViewKind Kind { get; set; }

    /// <summary>Gets or sets the number of items the source holds.</summary>
    [Params(1, 64, 4_096)]
    public int ItemCount { get; set; }

    /// <summary>Fills the source and builds the view.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = [];
        _filters = new BehaviorSignal<Func<int, bool>>(IsEven);
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
        }

        for (var i = 0; i < _batch.Length; i++)
        {
            _batch[i] = ItemCount + i;
        }

        _next = ItemCount + BatchSize;
        _view = CreateView();
    }

    /// <summary>Releases the view and the source.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _view?.Dispose();
        (_filters as IDisposable)?.Dispose();
        _list.Dispose();
    }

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
        using var view = CreateView();
        return _list.Count;
    }

    /// <summary>Gets whether an item passes the shared filter.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> for even items.</returns>
    private static bool IsEven(int item) => (item & 1) == 0;

    /// <summary>Gets the group an item falls into.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The group key.</returns>
    private static int GroupOf(int item) => item % GroupCount;

    /// <summary>Creates the view under test.</summary>
    /// <returns>The view.</returns>
    private IDisposable CreateView() =>
        Kind switch
        {
            ViewKind.Source => _list.CreateView(IsEven, Sequencer.Immediate, throttleMs: 0),
            ViewKind.Filtered => ((IReactiveSource<int>)_list).CreateView(IsEven, Sequencer.Immediate, throttleMs: 0),
            ViewKind.Sorted => new SortedReactiveView<int>(_list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero),
            ViewKind.Grouped => new GroupedReactiveView<int, int>(_list, GroupOf, Sequencer.Immediate, TimeSpan.Zero),
            ViewKind.DynamicFiltered => new DynamicFilteredReactiveView<int>(_list, _filters, Sequencer.Immediate, TimeSpan.Zero),
            _ => new DynamicReactiveView<int>(_list, _filters, TimeSpan.Zero, Sequencer.Immediate),
        };
}
