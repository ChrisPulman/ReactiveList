// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Signals;

namespace ReactiveList.Benchmarks;

/// <summary>Measures building views over a populated <see cref="QuaternaryList{T}"/>, whose notifications arrive on a background pump.</summary>
[MemoryDiagnoser]
public class QuaternaryViewCreateBenchmarks : IDisposable
{
    /// <summary>The name of the secondary index.</summary>
    private const string IndexName = "bucket";

    /// <summary>The number of buckets the index holds.</summary>
    private const int BucketCount = 3;

    /// <summary>The source list.</summary>
    private readonly QuaternaryList<int> _list = [];

    /// <summary>Supplies the index keys.</summary>
    private readonly BehaviorSignal<int[]> _keys = new([1]);

    /// <summary>Non-zero once disposed.</summary>
    private int _disposed;

    /// <summary>Gets or sets the number of items the source holds.</summary>
    [Params(1, 64, 4_096)]
    public int ItemCount { get; set; }

    /// <summary>Builds the source.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list.AddIndex(IndexName, static item => item % BucketCount);
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
        }
    }

    /// <summary>Releases the source.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <summary>Creates and disposes a filtered view over the quaternary source.</summary>
    /// <returns>The source count.</returns>
    [Benchmark]
    public int FilteredViewCreateDispose()
    {
        using var view = ((IReactiveSource<int>)_list).CreateView(static item => (item & 1) == 0, Sequencer.Immediate, throttleMs: 0);
        return _list.Count;
    }

    /// <summary>Creates and disposes a secondary index view over the quaternary source.</summary>
    /// <returns>The source count.</returns>
    [Benchmark]
    public int SecondaryIndexViewCreateDispose()
    {
        using var view = new DynamicSecondaryIndexReactiveView<int, int>(_list, IndexName, _keys, Sequencer.Immediate, TimeSpan.Zero);
        return _list.Count;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the source.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _keys.Dispose();
        _list.Dispose();
    }
}
