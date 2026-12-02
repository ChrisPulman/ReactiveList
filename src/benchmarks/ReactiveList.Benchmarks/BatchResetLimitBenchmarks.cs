// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Specialized;
using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures a filtered view that listens for changes while large batches arrive, with and without a batch reset limit.</summary>
[MemoryDiagnoser]
public class BatchResetLimitBenchmarks
{
    /// <summary>The limit used when the limit is switched on.</summary>
    private const int Limit = 32;

    /// <summary>The source list the view observes.</summary>
    private ReactiveList<int> _list = null!;

    /// <summary>The view under test.</summary>
    private ReactiveView<int>? _view;

    /// <summary>The items added and removed by each iteration.</summary>
    private int[] _batch = [];

    /// <summary>The number of collection notifications received.</summary>
    private int _notifications;

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Gets or sets the number of items in each batch.</summary>
    [Params(1_024, 10_000)]
    public int BatchSize { get; set; }

    /// <summary>Gets or sets a value indicating whether the view raises one reset for a large batch.</summary>
    [Params(false, true)]
    public bool UseLimit { get; set; }

    /// <summary>Builds the view and attaches a change handler.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = [];
        _batch = new int[BatchSize];
        for (var i = 0; i < _batch.Length; i++)
        {
            _batch[i] = i;
        }

        _view = ((IReactiveSource<int>)_list).CreateView(static item => (item & 1) == 0, Sequencer.Immediate, throttleMs: 0);
        if (UseLimit)
        {
            _view.BatchResetLimit = Limit;
        }

        ((INotifyCollectionChanged)_view.Items).CollectionChanged += OnChanged;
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
        _list.Dispose();
    }

    /// <summary>Adds a large batch and removes it again.</summary>
    /// <returns>The number of notifications received so far.</returns>
    [Benchmark]
    public int BatchAddRemove()
    {
        _list.AddRange(_batch);
        _list.Remove((IEnumerable<int>)_batch);
        return Volatile.Read(ref _notifications);
    }

    /// <summary>Counts a notification.</summary>
    /// <param name="sender">The collection.</param>
    /// <param name="args">The notification.</param>
    private void OnChanged(object? sender, NotifyCollectionChangedEventArgs args) =>
        _ = Interlocked.Increment(ref _notifications);
}
