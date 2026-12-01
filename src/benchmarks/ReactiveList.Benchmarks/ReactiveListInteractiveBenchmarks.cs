// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Specialized;

namespace ReactiveList.Benchmarks;

/// <summary>Measures <see cref="ReactiveList{T}"/> operations at interactive sizes while a UI-style observer is attached.</summary>
[MemoryDiagnoser]
public class ReactiveListInteractiveBenchmarks : IDisposable
{
    /// <summary>The value toggled in and out of the list.</summary>
    private const int ProbeValue = -1;

    /// <summary>Divides the count to get the size of a batch.</summary>
    private const int HalfDivisor = 2;

    /// <summary>Holds the list under test.</summary>
    private ReactiveList<int> _list = new();

    /// <summary>Holds the subscription to the stream.</summary>
    private IDisposable? _subscription;

    /// <summary>Counts the notifications seen by the observers.</summary>
    private int _notifications;

    /// <summary>Gets or sets the number of items in the list.</summary>
    [Params(16, 128)]
    public int Count { get; set; }

    /// <summary>Creates a populated list with a collection-changed handler and a stream subscriber.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var data = new int[Count];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = i;
        }

        _list = new(data);
        _list.CollectionChanged += OnCollectionChanged;
        _subscription = _list.Stream.SubscribeObserver(OnStream);
    }

    /// <summary>Releases the list and subscription.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Benchmarks adding then removing one item with observers attached.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Add_Remove_Observed()
    {
        _list.Add(ProbeValue);
        _ = _list.Remove(ProbeValue);
        return _notifications;
    }

    /// <summary>Benchmarks inserting then removing at the front with observers attached.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Insert_RemoveAt_Observed()
    {
        _list.Insert(0, ProbeValue);
        _list.RemoveAt(0);
        return _notifications;
    }

    /// <summary>Benchmarks moving one item and moving it back with observers attached.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Move_Observed()
    {
        _list.Move(0, Count - 1);
        _list.Move(Count - 1, 0);
        return _notifications;
    }

    /// <summary>Benchmarks replacing the whole contents with observers attached.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int ReplaceAll_Observed()
    {
        _list.ReplaceAll(_list.ToArray());
        return _notifications;
    }

    /// <summary>Benchmarks removing and re-adding a batch with observers attached.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int RemoveRange_AddRange_Observed()
    {
        var half = Count / HalfDivisor;
        var removed = _list.ToArray()[..half];
        _list.RemoveRange(0, half);
        _list.InsertRange(0, removed);
        return _notifications;
    }

    /// <summary>Benchmarks a batch edit whose changes cancel out, which announces nothing.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Edit_NetZero_Observed()
    {
        _list.Edit(static editor =>
        {
            editor.Add(ProbeValue);
            _ = editor.Remove(ProbeValue);
        });
        return _notifications;
    }

    /// <summary>Benchmarks two batch edits, one adding and one removing an item, with observers attached.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Edit_NetChange_Observed()
    {
        _list.Edit(static editor => editor.Add(ProbeValue));
        _list.Edit(static editor => _ = editor.Remove(ProbeValue));
        return _notifications;
    }

    /// <summary>Benchmarks taking a snapshot array.</summary>
    /// <returns>The snapshot length.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToArray_Snapshot() => _list.ToArray().Length;

    /// <summary>Benchmarks enumerating the list.</summary>
    /// <returns>The sum of the items.</returns>
    [Benchmark]
    public int Enumerate()
    {
        var sum = 0;
        foreach (var item in _list)
        {
            sum += item;
        }

        return sum;
    }

    /// <summary>Releases the list and subscription.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _subscription?.Dispose();
        _list.CollectionChanged -= OnCollectionChanged;
        _list.Dispose();
    }

    /// <summary>Counts a collection-changed notification.</summary>
    /// <param name="sender">The list.</param>
    /// <param name="args">The notification arguments.</param>
    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) => _notifications++;

    /// <summary>Counts a stream notification.</summary>
    /// <param name="notification">The notification.</param>
    private void OnStream(ReactiveList.Core.CacheNotify<int> notification) => _notifications++;
}
