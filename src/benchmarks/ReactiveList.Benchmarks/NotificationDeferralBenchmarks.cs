// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Views;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveList.Benchmarks;

/// <summary>Compares individual notifications with a single reset for the same writes.</summary>
[MemoryDiagnoser]
public class NotificationDeferralBenchmarks : IDisposable
{
    /// <summary>The size of the interactive view.</summary>
    private const int InteractiveCount = 64;

    /// <summary>The list receiving the writes.</summary>
    private ReactiveList<int> _list = null!;

    /// <summary>The sharded list receiving writes from several workers.</summary>
    private QuaternaryList<int> _sharded = null!;

    /// <summary>The active view for the interactive case.</summary>
    private SortedReactiveView<int>? _view;

    /// <summary>The write pair executed on each shard worker.</summary>
    private Action<int> _mutateShard = null!;

    /// <summary>The disposal latch.</summary>
    private int _disposed;

    /// <summary>Gets or sets the number of items in the collection.</summary>
    [Params(1, InteractiveCount, 4_096)]
    public int ItemCount { get; set; }

    /// <summary>Gets or sets a value indicating whether to defer notifications.</summary>
    [Params(false, true)]
    public bool Deferred { get; set; }

    /// <summary>Creates the sources and attaches a view for the interactive case.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = [.. Enumerable.Range(0, ItemCount)];
        _sharded = [.. Enumerable.Range(0, ItemCount)];
        _mutateShard = MutateShard;
        if (ItemCount == InteractiveCount)
        {
            _view = new(_list, Comparer<int>.Default, Sequencer.Immediate, TimeSpan.Zero);
        }
    }

    /// <summary>Disposes the sources and the view.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Adds and removes items with and without a deferral.</summary>
    /// <returns>The number of items after the writes.</returns>
    [Benchmark]
    public int List_AddRemove()
    {
        using var deferral = Deferred ? _list.DeferNotifications() : default;
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(ItemCount + i);
            _list.RemoveAt(_list.Count - 1);
        }

        return _list.Count;
    }

    /// <summary>Runs contention on the bulk case and direct writes on smaller cases.</summary>
    /// <returns>The number of items after the writes.</returns>
    [Benchmark]
    public int Sharded_AddRemove()
    {
        using var deferral = Deferred ? _sharded.DeferNotifications() : default;
        if (ItemCount <= InteractiveCount)
        {
            for (var i = 0; i < ItemCount; i++)
            {
                MutateShard(i);
            }
        }
        else
        {
            _ = Parallel.For(0, ItemCount, _mutateShard);
        }

        return _sharded.Count;
    }

    /// <summary>Disposes the managed benchmark state.</summary>
    /// <param name="disposing">Whether to release managed state.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _view?.Dispose();
        _list.Dispose();
        _sharded.Dispose();
    }

    /// <summary>Writes one distinct item and removes it from the same shard.</summary>
    /// <param name="index">The offset used to select an item outside the initial contents.</param>
    private void MutateShard(int index)
    {
        var item = ItemCount + index;
        _sharded.Add(item);
        _ = _sharded.Remove(item);
    }
}
