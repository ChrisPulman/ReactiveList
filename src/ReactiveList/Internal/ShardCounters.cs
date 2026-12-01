// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Holds the item count and the unobserved-change count of one shard on cache lines of its own.</summary>
/// <remarks>The counters are written while the owning shard lock is held, so shards that are written at the same time do not
/// share a cache line. The padding keeps the neighbouring shards' counters off the line that a writer owns.</remarks>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit, Size = 192)]
internal sealed class ShardCounters
{
    /// <summary>The number of items in the shard.</summary>
    [System.Runtime.InteropServices.FieldOffset(64)]
    private int _count;

    /// <summary>The number of changes made while nobody observed the collection.</summary>
    [System.Runtime.InteropServices.FieldOffset(72)]
    private long _unobservedVersion;

    /// <summary>Gets the number of items in the shard.</summary>
    internal int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _count);
    }

    /// <summary>Gets the number of changes made while nobody observed the collection.</summary>
    internal long UnobservedVersion
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _unobservedVersion);
    }

    /// <summary>Changes the count; call while the shard write lock is held.</summary>
    /// <param name="delta">The number of items added, or the negated number removed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Add(int delta) => Volatile.Write(ref _count, Volatile.Read(ref _count) + delta);

    /// <summary>Changes the count from a thread that does not hold the shard lock.</summary>
    /// <param name="delta">The number of items added, or the negated number removed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddShared(int delta) => Interlocked.Add(ref _count, delta);

    /// <summary>Sets the count; call while the shard write lock is held.</summary>
    /// <param name="value">The new count.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Set(int value) => Volatile.Write(ref _count, value);

    /// <summary>Records one unobserved change; call while the shard write lock is held.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BumpVersion() => Volatile.Write(ref _unobservedVersion, Volatile.Read(ref _unobservedVersion) + 1);
}
