// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Measures a filtered view while a range is inserted into and removed from the middle of its source.</summary>
[MemoryDiagnoser]
public class FilteredViewRangeBenchmarks : IDisposable
{
    /// <summary>The number of items in the unchanged source.</summary>
    private const int SourceSize = 10_000;

    /// <summary>The index the range is inserted at and removed from.</summary>
    private const int Middle = SourceSize / 2;

    /// <summary>The values are included when they are divisible by this number.</summary>
    private const int Divisor = 2;

    /// <summary>The source list.</summary>
    private ReactiveList<int>? _source;

    /// <summary>The view observing the source.</summary>
    private FilteredReactiveView<int>? _view;

    /// <summary>The values inserted and removed.</summary>
    private int[] _range = [];

    /// <summary>Gets or sets the number of items in the range.</summary>
    [Params(16, 1_024)]
    public int RangeSize { get; set; }

    /// <summary>Creates the source and the view.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = [.. Enumerable.Range(0, SourceSize)];
        _range = [.. Enumerable.Range(SourceSize, RangeSize)];
        _view = new(_source, static item => item % Divisor == 0, Sequencer.Immediate, TimeSpan.Zero);
    }

    /// <summary>Inserts the range in the middle, then removes it by position.</summary>
    /// <returns>The view count afterwards.</returns>
    [Benchmark]
    public int InsertThenRemoveMiddleRange()
    {
        _source!.InsertRange(Middle, _range);
        _source.RemoveRange(Middle, RangeSize);
        return _view!.Count;
    }

    /// <summary>Closes the view and its source.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Closes the view and its source.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _view?.Dispose();
        _source?.Dispose();
    }
}
