// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Counts how many copies of each item a removal still has to take, using pooled arrays so the count itself allocates nothing.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>Items are compared with <see cref="EqualityComparer{T}.Default"/>. The capacity is fixed when the counts are created, so the
/// caller gives the number of items it will add. Call <see cref="Dispose"/> to return the arrays to the pool.</remarks>
internal struct PooledItemCounts<T> : IDisposable, IEquatable<PooledItemCounts<T>>
{
    /// <summary>The fewest buckets the counts use.</summary>
    private const int MinimumBuckets = 4;

    /// <summary>The bucket heads; each holds the one-based position of the first entry in its chain, or zero.</summary>
    private int[]? _buckets;

    /// <summary>The distinct items with the copies still to remove.</summary>
    private Entry[]? _entries;

    /// <summary>The number of entries in use.</summary>
    private int _used;

    /// <summary>The mask that turns a hash into a bucket position.</summary>
    private int _mask;

    /// <inheritdoc/>
    public readonly bool Equals(PooledItemCounts<T> other) =>
        ReferenceEquals(_buckets, other._buckets) && ReferenceEquals(_entries, other._entries) && _used == other._used;

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is PooledItemCounts<T> other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode() => 0;

    /// <summary>Returns the arrays to the pool.</summary>
    public void Dispose()
    {
        var buckets = _buckets;
        var entries = _entries;
        _buckets = null;
        _entries = null;
        if (buckets is not null)
        {
            ArrayPool<int>.Shared.Return(buckets);
        }

        if (entries is not null)
        {
            ArrayPool<Entry>.Shared.Return(entries, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
        }
    }

    /// <summary>Creates counts that can hold up to <paramref name="capacity"/> distinct items.</summary>
    /// <param name="capacity">The largest number of items that will be added.</param>
    /// <returns>The empty counts.</returns>
    internal static PooledItemCounts<T> Create(int capacity)
    {
        var bucketCount = (int)BitOperationsCompat.RoundUpToPowerOf2((uint)Math.Max(capacity, MinimumBuckets));
        var buckets = ArrayPool<int>.Shared.Rent(bucketCount);
        buckets.AsSpan(0, bucketCount).Clear();

        // The mask is taken from the requested size because a rented array can be longer than asked.
        return new() { _buckets = buckets, _entries = ArrayPool<Entry>.Shared.Rent(capacity), _mask = bucketCount - 1 };
    }

    /// <summary>Adds one copy to remove.</summary>
    /// <param name="item">The item to remove.</param>
    internal void Add(T item)
    {
        var hash = GetHash(item);
        var entries = _entries!;
        ref var head = ref _buckets![hash & _mask];
        for (var position = head - 1; position >= 0; position = entries[position].Next)
        {
            ref var existing = ref entries[position];
            if (existing.Hash != hash || !EqualityComparer<T>.Default.Equals(existing.Item, item))
            {
                continue;
            }

            existing.Remaining++;
            return;
        }

        entries[_used] = new(item, hash, 1, head - 1);
        _used++;
        head = _used;
    }

    /// <summary>Takes one copy off the count when the item still has one to remove.</summary>
    /// <param name="item">The item found in a shard.</param>
    /// <returns><see langword="true"/> when the item is to be removed.</returns>
    internal readonly bool TryConsume(T item)
    {
        var hash = GetHash(item);
        var entries = _entries!;
        for (var position = _buckets![hash & _mask] - 1; position >= 0; position = entries[position].Next)
        {
            ref var entry = ref entries[position];
            if (entry.Hash != hash || !EqualityComparer<T>.Default.Equals(entry.Item, item))
            {
                continue;
            }

            if (entry.Remaining == 0)
            {
                return false;
            }

            entry.Remaining--;
            return true;
        }

        return false;
    }

    /// <summary>Gets the non-negative hash of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The hash, with the sign bit cleared.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetHash(T item) => item is null ? 0 : EqualityComparer<T>.Default.GetHashCode(item) & int.MaxValue;

    /// <summary>Holds one distinct item and the copies still to remove.</summary>
    /// <param name="Item">The item.</param>
    /// <param name="Hash">The non-negative hash of the item.</param>
    /// <param name="Remaining">The copies still to remove.</param>
    /// <param name="Next">The position of the next entry in the chain, or -1.</param>
    private record struct Entry(T Item, int Hash, int Remaining, int Next);
}
