// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides stateless locking, partitioning, projection, and pooled-buffer helpers for quaternary collections.</summary>
internal static class QuaternaryShardHelpers
{
    /// <summary>Throws when a copy destination index is negative.</summary>
    /// <param name="value">The index to check.</param>
    /// <param name="paramName">The parameter name reported in the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfNegative(int value, string paramName)
    {
#if NET8_0_OR_GREATER
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
#else
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, "The index is less than zero.");
        }
#endif
    }

    /// <summary>Acquires write locks on every shard in strict ascending index order.</summary>
    /// <param name="locks">The shard locks to enter.</param>
    /// <remarks>If a lock cannot be taken, the locks already held are released before the exception propagates.</remarks>
    internal static void EnterAllWriteLocks(ReaderWriterLockSlim[] locks)
    {
        ArgumentExceptionHelper.ThrowIfNull(locks);

        var acquired = 0;
        try
        {
            for (; acquired < locks.Length; acquired++)
            {
                locks[acquired].EnterWriteLock();
            }
        }
        catch
        {
            ExitWriteLocks(locks, acquired);
            throw;
        }
    }

    /// <summary>Releases write locks on every shard in reverse index order.</summary>
    /// <param name="locks">The shard locks to exit.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ExitAllWriteLocks(ReaderWriterLockSlim[] locks)
    {
        ArgumentExceptionHelper.ThrowIfNull(locks);

        ExitWriteLocks(locks, locks.Length);
    }

    /// <summary>Acquires read locks on every shard in strict ascending index order.</summary>
    /// <param name="locks">The shard locks to enter.</param>
    /// <remarks>If a lock cannot be taken, the locks already held are released before the exception propagates.</remarks>
    internal static void EnterAllReadLocks(ReaderWriterLockSlim[] locks)
    {
        ArgumentExceptionHelper.ThrowIfNull(locks);

        var acquired = 0;
        try
        {
            for (; acquired < locks.Length; acquired++)
            {
                locks[acquired].EnterReadLock();
            }
        }
        catch
        {
            ExitReadLocks(locks, acquired);
            throw;
        }
    }

    /// <summary>Releases read locks on every shard in reverse index order.</summary>
    /// <param name="locks">The shard locks to exit.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ExitAllReadLocks(ReaderWriterLockSlim[] locks)
    {
        ArgumentExceptionHelper.ThrowIfNull(locks);

        ExitReadLocks(locks, locks.Length);
    }

    /// <summary>Appends an item to a lazily rented pooled buffer, growing the buffer when full.</summary>
    /// <typeparam name="T">The element type stored in the buffer.</typeparam>
    /// <param name="buffer">The rented array reference, initialized on first append.</param>
    /// <param name="count">The number of valid elements currently stored in <paramref name="buffer"/>.</param>
    /// <param name="item">The item to append.</param>
    /// <param name="initialCapacity">The minimum initial rental size when <paramref name="buffer"/> is <see langword="null"/>.</param>
    /// <param name="growthFactor">The multiplier applied when <paramref name="buffer"/> is full.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AppendPooled<T>(
        ref T[]? buffer,
        ref int count,
        T item,
        int initialCapacity,
        int growthFactor)
    {
        buffer ??= ArrayPool<T>.Shared.Rent(initialCapacity);
        if (count >= buffer.Length)
        {
            GrowPooledBuffer(ref buffer, count, growthFactor);
        }

        buffer[count] = item;
        count++;
    }

    /// <summary>Replaces a full pooled array with a larger rental while preserving the first <paramref name="activeCount"/> items.</summary>
    /// <typeparam name="T">The element type stored in the buffer.</typeparam>
    /// <param name="buffer">The rented array reference to grow.</param>
    /// <param name="activeCount">The number of active elements to copy into the new rental.</param>
    /// <param name="growthFactor">The capacity multiplier applied to the current buffer length.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void GrowPooledBuffer<T>(ref T[] buffer, int activeCount, int growthFactor)
    {
        ArgumentExceptionHelper.ThrowIfNull(buffer);

        var nextCapacity = Math.Max(1, buffer.Length * growthFactor);
        var expanded = ArrayPool<T>.Shared.Rent(nextCapacity);
        buffer.AsSpan(0, activeCount).CopyTo(expanded);
        ArrayPool<T>.Shared.Return(buffer, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
        buffer = expanded;
    }

    /// <summary>Collects elements across all shards while acquiring and releasing each shard's read lock in order.</summary>
    /// <typeparam name="TShard">The shard container type.</typeparam>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="locks">The per-shard reader-writer locks.</param>
    /// <param name="shards">The shard containers.</param>
    /// <param name="initialCapacity">The initial list capacity hint.</param>
    /// <param name="copyShard">Copies projected items from one shard into the destination list.</param>
    /// <returns>A list containing the collected items across all shards.</returns>
    internal static List<TResult> CollectFromShardsReadLocked<TShard, TResult>(
        ReaderWriterLockSlim[] locks,
        TShard[] shards,
        int initialCapacity,
        Action<TShard, List<TResult>> copyShard)
    {
        ArgumentExceptionHelper.ThrowIfNull(locks);
        ArgumentExceptionHelper.ThrowIfNull(shards);
        ArgumentExceptionHelper.ThrowIfNull(copyShard);

        var result = new List<TResult>(Math.Max(0, initialCapacity));
        for (var i = 0; i < shards.Length; i++)
        {
            locks[i].EnterReadLock();
            try
            {
                copyShard(shards[i], result);
            }
            finally
            {
                locks[i].ExitReadLock();
            }
        }

        return result;
    }

    /// <summary>Collects elements across all shards when shard locks are already held by the caller.</summary>
    /// <typeparam name="TShard">The shard container type.</typeparam>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="shards">The shard containers.</param>
    /// <param name="initialCapacity">The initial list capacity hint.</param>
    /// <param name="copyShard">Copies projected items from one shard into the destination list.</param>
    /// <returns>A list containing the collected items across all shards.</returns>
    internal static List<TResult> CollectFromShardsUnsafe<TShard, TResult>(
        TShard[] shards,
        int initialCapacity,
        Action<TShard, List<TResult>> copyShard)
    {
        ArgumentExceptionHelper.ThrowIfNull(shards);
        ArgumentExceptionHelper.ThrowIfNull(copyShard);

        var result = new List<TResult>(Math.Max(0, initialCapacity));
        for (var i = 0; i < shards.Length; i++)
        {
            copyShard(shards[i], result);
        }

        return result;
    }

    /// <summary>Computes per-item shard assignments and per-shard counts for a contiguous span of items.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items to partition.</param>
    /// <param name="shardIndexes">Receives the target shard index for each item in <paramref name="items"/>.</param>
    /// <param name="shardCounts">Receives the number of items routed to each shard.</param>
    /// <param name="getShard">Computes the target shard index for an item.</param>
    /// <returns>A <see cref="ShardPartitionSummary"/> describing the partitioned batch.</returns>
    internal static ShardPartitionSummary PartitionSpan<T>(
        ReadOnlySpan<T> items,
        Span<int> shardIndexes,
        Span<int> shardCounts,
        Func<T, int> getShard)
    {
        ArgumentExceptionHelper.ThrowIfNull(getShard);

        shardCounts.Clear();
        var mask = 0;
        for (var i = 0; i < items.Length; i++)
        {
            var shardIndex = getShard(items[i]);
            shardIndexes[i] = shardIndex;
            shardCounts[shardIndex]++;
            mask |= 1 << shardIndex;
        }

        return new(items.Length, mask);
    }

    /// <summary>Computes per-item shard assignments and per-shard counts for the first <paramref name="count"/> list items.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The source list to partition.</param>
    /// <param name="count">The number of items to read from <paramref name="items"/>.</param>
    /// <param name="shardIndexes">Receives the target shard index for each item.</param>
    /// <param name="shardCounts">Receives the number of items routed to each shard.</param>
    /// <param name="getShard">Computes the target shard index for an item.</param>
    /// <returns>A <see cref="ShardPartitionSummary"/> describing the partitioned batch.</returns>
    internal static ShardPartitionSummary PartitionList<T>(
        IList<T> items,
        int count,
        Span<int> shardIndexes,
        Span<int> shardCounts,
        Func<T, int> getShard)
    {
        ArgumentExceptionHelper.ThrowIfNull(items);
        ArgumentExceptionHelper.ThrowIfNull(getShard);

        shardCounts.Clear();
        var mask = 0;
        for (var i = 0; i < count; i++)
        {
            var shardIndex = getShard(items[i]);
            shardIndexes[i] = shardIndex;
            shardCounts[shardIndex]++;
            mask |= 1 << shardIndex;
        }

        return new(count, mask);
    }

    /// <summary>Releases the first <paramref name="held"/> write locks in reverse index order.</summary>
    /// <param name="locks">The shard locks.</param>
    /// <param name="held">The number of leading locks that are held.</param>
    private static void ExitWriteLocks(ReaderWriterLockSlim[] locks, int held)
    {
        for (var i = held - 1; i >= 0; i--)
        {
            locks[i].ExitWriteLock();
        }
    }

    /// <summary>Releases the first <paramref name="held"/> read locks in reverse index order.</summary>
    /// <param name="locks">The shard locks.</param>
    /// <param name="held">The number of leading locks that are held.</param>
    private static void ExitReadLocks(ReaderWriterLockSlim[] locks, int held)
    {
        for (var i = held - 1; i >= 0; i--)
        {
            locks[i].ExitReadLock();
        }
    }
}
