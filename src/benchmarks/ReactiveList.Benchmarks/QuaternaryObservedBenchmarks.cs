// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Core;

namespace ReactiveList.Benchmarks;

/// <summary>Measures producer-side cost of quaternary collections with 16 to 128 items and an active stream observer.</summary>
[MemoryDiagnoser]
public class QuaternaryObservedBenchmarks : IDisposable
{
    /// <summary>The divisor that halves the item count.</summary>
    private const int HalfDivisor = 2;

    /// <summary>The divisor selecting items removed by predicate benchmarks.</summary>
    private const int RemoveDivisor = 4;

    /// <summary>The input items.</summary>
    private int[] _data = [];

    /// <summary>The input dictionary entries.</summary>
    private KeyValuePair<int, int>[] _pairs = [];

    /// <summary>The list under test.</summary>
    private QuaternaryList<int> _list = new();

    /// <summary>The dictionary under test.</summary>
    private QuaternaryDictionary<int, int> _dictionary = new();

    /// <summary>The subscription to the list stream.</summary>
    private IDisposable? _listSubscription;

    /// <summary>The subscription to the dictionary stream.</summary>
    private IDisposable? _dictionarySubscription;

    /// <summary>The number of notifications received.</summary>
    private int _events;

    /// <summary>Gets or sets the number of items used by each benchmark.</summary>
    [Params(16, 128)]
    public int ItemCount { get; set; }

    /// <summary>Creates the collections and subscribes to their streams.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _data = new int[ItemCount];
        _pairs = new KeyValuePair<int, int>[ItemCount];
        for (var i = 0; i < ItemCount; i++)
        {
            _data[i] = i;
            _pairs[i] = new(i, i);
        }

        _list = new();
        _dictionary = new();
        _listSubscription = _list.Stream.SubscribeObserver(CountEvent);
        _dictionarySubscription = _dictionary.Stream.SubscribeObserver(CountDictionaryEvent);
    }

    /// <summary>Releases the subscriptions and collections.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Adds items one at a time and clears the list.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int List_AddEach_Clear()
    {
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
        }

        _list.Clear();
        return Volatile.Read(ref _events);
    }

    /// <summary>Adds the items as one batch and clears the list.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int List_AddRange_Clear()
    {
        _list.AddRange(_data);
        _list.Clear();
        return Volatile.Read(ref _events);
    }

    /// <summary>Adds the items as a batch, removes a quarter by predicate and clears.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int List_AddRange_RemoveMany_Clear()
    {
        _list.AddRange(_data);
        _ = _list.RemoveMany(static i => i % RemoveDivisor == 0);
        _list.Clear();
        return Volatile.Read(ref _events);
    }

    /// <summary>Adds the items as a batch, removes half by range and clears.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int List_AddRange_RemoveRange_Clear()
    {
        _list.AddRange(_data);
        _list.RemoveRange(_data.AsSpan(0, ItemCount / HalfDivisor).ToArray());
        _list.Clear();
        return Volatile.Read(ref _events);
    }

    /// <summary>Adds entries as a batch and clears the dictionary.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Dictionary_AddRange_Clear()
    {
        _dictionary.AddRange(_pairs);
        _dictionary.Clear();
        return Volatile.Read(ref _events);
    }

    /// <summary>Adds entries one at a time, removes a quarter by predicate and clears.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int Dictionary_AddEach_RemoveMany_Clear()
    {
        for (var i = 0; i < ItemCount; i++)
        {
            _dictionary.AddOrUpdate(i, i);
        }

        _ = _dictionary.RemoveMany(static pair => pair.Key % RemoveDivisor == 0);
        _dictionary.Clear();
        return Volatile.Read(ref _events);
    }

    /// <summary>Releases the subscriptions and collections.</summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _listSubscription?.Dispose();
        _dictionarySubscription?.Dispose();
        _list.Dispose();
        _dictionary.Dispose();
    }

    /// <summary>Counts a list notification.</summary>
    /// <param name="notification">The notification.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CountEvent(CacheNotify<int> notification) => Interlocked.Add(ref _events, notification.Action == CacheAction.Cleared ? 1 : 0);

    /// <summary>Counts a dictionary notification.</summary>
    /// <param name="notification">The notification.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CountDictionaryEvent(CacheNotify<KeyValuePair<int, int>> notification) =>
        Interlocked.Add(ref _events, notification.Action == CacheAction.Cleared ? 1 : 0);
}
