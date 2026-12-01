// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveList.Core;

namespace ReactiveList.Benchmarks;

/// <summary>Measures the versioned snapshot and the versioned stream against their plain counterparts.</summary>
[MemoryDiagnoser]
public class QuaternaryVersionedBenchmarks : IDisposable
{
    /// <summary>The item added and removed by the stream benchmarks.</summary>
    private const int Probe = 1_000_001;

    /// <summary>The list under test.</summary>
    private QuaternaryList<int> _list = new();

    /// <summary>The list whose changes are observed through <see cref="QuaternaryList{T}.Stream"/>.</summary>
    private QuaternaryList<int> _plainStreamList = new();

    /// <summary>The list whose changes are observed through <see cref="QuaternaryList{T}.VersionedStream"/>.</summary>
    private QuaternaryList<int> _versionedStreamList = new();

    /// <summary>The subscription to the plain stream.</summary>
    private IDisposable? _plainSubscription;

    /// <summary>The subscription to the versioned stream.</summary>
    private IDisposable? _versionedSubscription;

    /// <summary>The number of notifications received.</summary>
    private int _events;

    /// <summary>Gets or sets the number of items in the list under test.</summary>
    [Params(0, 16, 128, 10_000)]
    public int ItemCount { get; set; }

    /// <summary>Creates the lists and subscribes to the streams.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _list = new();
        _plainStreamList = new();
        _versionedStreamList = new();
        for (var i = 0; i < ItemCount; i++)
        {
            _list.Add(i);
        }

        _plainSubscription = _plainStreamList.Stream.Subscribe(new CountingObserver<CacheNotify<int>>(this));
        _versionedSubscription = _versionedStreamList.VersionedStream.Subscribe(new CountingObserver<VersionedNotification<int>>(this));
    }

    /// <summary>Releases the subscriptions and lists.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Copies the list to an array.</summary>
    /// <returns>The array length.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToArray() => _list.ToArray().Length;

    /// <summary>Copies the list to an array together with its version.</summary>
    /// <returns>The array length.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CopyVersioned() => _list.CopyVersioned(out _).Length;

    /// <summary>Adds and removes one item with a subscriber on the plain stream.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int AddRemove_PlainStream()
    {
        _plainStreamList.Add(Probe);
        _ = _plainStreamList.Remove(Probe);
        return Volatile.Read(ref _events);
    }

    /// <summary>Adds and removes one item with a subscriber on the versioned stream.</summary>
    /// <returns>The notification count.</returns>
    [Benchmark]
    public int AddRemove_VersionedStream()
    {
        _versionedStreamList.Add(Probe);
        _ = _versionedStreamList.Remove(Probe);
        return Volatile.Read(ref _events);
    }

    /// <summary>Releases the subscriptions and lists.</summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _plainSubscription?.Dispose();
        _versionedSubscription?.Dispose();
        _list.Dispose();
        _plainStreamList.Dispose();
        _versionedStreamList.Dispose();
    }

    /// <summary>Counts the notifications an observer receives.</summary>
    /// <typeparam name="T">The notification type.</typeparam>
    /// <param name="owner">The benchmark that holds the counter.</param>
    private sealed class CountingObserver<T>(QuaternaryVersionedBenchmarks owner) : IObserver<T>
    {
        /// <inheritdoc/>
        public void OnNext(T value) => _ = Interlocked.Increment(ref owner._events);

        /// <inheritdoc/>
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc/>
        public void OnCompleted()
        {
        }
    }
}
