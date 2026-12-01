// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides the stateless counting, versioning, publishing, index and lifecycle helpers shared by the sharded collections.</summary>
/// <remarks>Every method works on the <see cref="QuaternaryState{TItem, TValue}"/> it is given. Shard locks are always taken in ascending
/// order and released in reverse order, and notifications are queued while the shard lock is held and delivered by a single reader.</remarks>
internal static class QuaternaryCore
{
    /// <summary>The fixed number of shards used by every sharded collection.</summary>
    internal const int FixedShardCount = 4;

    /// <summary>Cached property-change arguments for the count.</summary>
    private static readonly PropertyChangedEventArgs CountPropertyChangedEventArgs = new(nameof(Count));

    /// <summary>Cached property-change arguments for the collection indexer.</summary>
    private static readonly PropertyChangedEventArgs ItemArrayPropertyChangedEventArgs = new("Item[]");

    /// <summary>Creates the state for a collection with the given shard containers.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="quads">The four shard containers.</param>
    /// <param name="objectName">The name of the collection type, reported when it is used after disposal.</param>
    /// <returns>The new collection state.</returns>
    internal static QuaternaryState<TItem, TValue> CreateState<TItem, TValue>(IQuad<TItem>[] quads, string objectName)
        where TItem : notnull =>
        new(
            quads,
            [
                new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
                new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
                new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion),
                new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion)
            ],
            new ShardCounter[FixedShardCount],
            new(),
            SynchronizationContext.Current,
            objectName);

    /// <summary>Gets the total number of items in all shards.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The sum of the shard counts, exact only while no writer is running.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Count<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        // Reading the last element first lets the JIT drop the bounds checks of the other three.
        var shards = state.Shards;
        var last = shards[3].Count;
        return shards[0].Count + shards[1].Count + shards[2].Count + last;
    }

    /// <summary>Gets the change-detection version, which grows with every modification.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The observed-change counter plus the per-shard unobserved-change counters.</returns>
    internal static long Version<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var shards = state.Shards;
        var last = shards[3].UnobservedVersion;
        return Interlocked.Read(ref state.Version) + shards[0].UnobservedVersion + shards[1].UnobservedVersion
            + shards[2].UnobservedVersion + last;
    }

    /// <summary>Throws when the collection has been disposed.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <exception cref="ObjectDisposedException">The collection is disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfDisposed<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        if (Volatile.Read(ref state.Disposed) != 0)
        {
            ThrowObjectDisposed(state.ObjectName);
        }
    }

    /// <summary>Gets a value indicating whether the collection has observable or legacy subscribers.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns><see langword="true"/> when change notifications need to be materialized.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool HasChangeObservers<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull =>
        (Volatile.Read(ref state.SubscriberCount) != 0 || Volatile.Read(ref state.CollectionChanged) is not null)
        && state.DeferralDepth == 0;

    /// <summary>Sums the item counts of every shard; call while the shard locks are held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>The total number of items stored in the shards.</returns>
    internal static int SumShardCounts<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var quads = state.Quads;
        var total = 0;
        for (var i = 0; i < FixedShardCount; i++)
        {
            total += quads[i].Count;
        }

        return total;
    }

    /// <summary>Changes the item count of a shard; call while that shard's write lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="shard">The shard whose count changes.</param>
    /// <param name="delta">The number of items added, or the negated number removed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddToShardCount<TItem, TValue>(QuaternaryState<TItem, TValue> state, int shard, int delta)
        where TItem : notnull =>
        state.Shards[shard].Add(delta);

    /// <summary>Recomputes every shard count from the shard contents; call while every shard write lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    internal static void SyncShardCounts<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var quads = state.Quads;
        for (var i = 0; i < FixedShardCount; i++)
        {
            state.Shards[i].Set(quads[i].Count);
        }
    }

    /// <summary>Queues a single-item notification and advances the version; call while the shard lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="shard">The shard whose write lock the caller holds, or a negative value when no shard lock is held.</param>
    /// <param name="action">The cache action type.</param>
    /// <param name="item">The item associated with the action.</param>
    /// <param name="previous">The previous item value for updates.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PublishLocked<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        int shard,
        CacheAction action,
        TItem? item,
        TItem? previous = default)
        where TItem : notnull
    {
        if (!BeginPublish(state, shard, out var version))
        {
            return;
        }

        QuaternaryEvents.Enqueue(state, new(action, item, null, -1, -1, previous), version);
    }

    /// <summary>Queues a batch notification that copies <paramref name="items"/>; call while the shard locks are held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="shard">The shard whose write lock the caller holds, or a negative value when no shard lock is held.</param>
    /// <param name="action">The cache action type.</param>
    /// <param name="items">The items to include; they are copied only when someone is listening.</param>
    /// <param name="includesReplacements">Whether the batch can replace existing entries.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PublishBatchLocked<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        int shard,
        CacheAction action,
        ReadOnlySpan<TItem> items,
        bool includesReplacements = false)
        where TItem : notnull
    {
        if (!BeginPublish(state, shard, out var version))
        {
            return;
        }

        var copy = items.ToArray();
        var batch = new PooledBatch<TItem>(copy, copy.Length, ReturnToPool: false);
        QuaternaryEvents.Enqueue(state, new(action, default, batch), version, requiresSnapshot: includesReplacements);
    }

    /// <summary>Advances the version without queuing anything; call while the shard write lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="shard">The shard whose write lock the caller holds.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AdvanceVersion<TItem, TValue>(QuaternaryState<TItem, TValue> state, int shard)
        where TItem : notnull =>
        state.Shards[shard].BumpVersion();

    /// <summary>Advances the version and queues an owned batch when someone is listening; call while the shard lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="shard">The shard whose write lock the caller holds.</param>
    /// <param name="action">The cache action type.</param>
    /// <param name="items">The buffer holding the items.</param>
    /// <param name="count">The number of valid items in <paramref name="items"/>.</param>
    internal static void PublishOwnedBatchLocked<TItem, TValue>(
        QuaternaryState<TItem, TValue> state,
        int shard,
        CacheAction action,
        TItem[] items,
        int count)
        where TItem : notnull
    {
        if (!BeginPublish(state, shard, out var version))
        {
            return;
        }

        var owned = count == items.Length ? items : items.AsSpan(0, count).ToArray();
        QuaternaryEvents.Enqueue(state, new(action, default, new(owned, owned.Length, ReturnToPool: false)), version);
    }

    /// <summary>Advances the version without a payload; call while every shard write lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="action">The cache action type.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PublishMarkerLocked<TItem, TValue>(QuaternaryState<TItem, TValue> state, CacheAction action)
        where TItem : notnull =>
        PublishLocked(state, 0, action, default);

    /// <summary>Raises the property change events for the count and the indexer; call after releasing locks.</summary>
    /// <param name="handler">The collection's property-changed handlers.</param>
    /// <param name="sender">The collection raising the events.</param>
    /// <param name="notify">Whether the mutation committed outside a deferral.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RaisePropertyChanged(PropertyChangedEventHandler? handler, object sender, bool notify)
    {
        if (!notify || handler is null)
        {
            return;
        }

        handler(sender, CountPropertyChangedEventArgs);
        handler(sender, ItemArrayPropertyChangedEventArgs);
    }

    /// <summary>Registers an index; call while every shard write lock is held.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="name">The index name.</param>
    /// <param name="index">The populated index.</param>
    internal static void RegisterIndex<TItem, TValue>(QuaternaryState<TItem, TValue> state, string name, ISecondaryIndex<TValue> index)
        where TItem : notnull
    {
        state.Indices[name] = index;
        var values = state.Indices.Values;
        var snapshot = new ISecondaryIndex<TValue>[values.Count];
        values.CopyTo(snapshot, 0);
        Volatile.Write(ref state.IndexList, snapshot);
    }

    /// <summary>Notifies every index of an added value without allocating.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="item">The value that was added.</param>
    /// <returns>The first exception a key selector threw, or <see langword="null"/>; the caller commits and announces the change and then rethrows it.</returns>
    /// <remarks>An index whose selector throws does not hold the value, and the other indexes are still updated.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Exception? IndexAdded<TItem, TValue>(QuaternaryState<TItem, TValue> state, TValue item)
        where TItem : notnull
    {
        var indexes = state.IndexList;
        return indexes.Length == 0 ? null : IndexAddedSlow(indexes, item);
    }

    /// <summary>Notifies every index of a removed value without allocating.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="item">The value that was removed.</param>
    /// <returns>The first exception a key selector threw, or <see langword="null"/>; the caller commits and announces the change and then rethrows it.</returns>
    /// <remarks>An index whose selector throws keeps its entry, and the other indexes are still updated.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Exception? IndexRemoved<TItem, TValue>(QuaternaryState<TItem, TValue> state, TValue item)
        where TItem : notnull
    {
        var indexes = state.IndexList;
        return indexes.Length == 0 ? null : IndexRemovedSlow(indexes, item);
    }

    /// <summary>Notifies every index that one value replaced another.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="previous">The value that was replaced.</param>
    /// <param name="item">The value that replaced it.</param>
    /// <returns>The first exception a key selector threw, or <see langword="null"/>; the caller commits and announces the change and then rethrows it.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Exception? IndexReplaced<TItem, TValue>(QuaternaryState<TItem, TValue> state, TValue previous, TValue item)
        where TItem : notnull
    {
        var indexes = state.IndexList;
        return indexes.Length == 0 ? null : IndexReplacedSlow(indexes, previous, item);
    }

    /// <summary>Throws a captured exception, keeping its original stack trace; does nothing for <see langword="null"/>.</summary>
    /// <param name="failure">The captured exception, if any.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RethrowIfFailed(Exception? failure)
    {
        if (failure is not null)
        {
            Rethrow(failure);
        }
    }

    /// <summary>Clears every registered index.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    internal static void ClearIndices<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var indexes = state.IndexList;
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i].Clear();
        }
    }

    /// <summary>Removes every item while holding all shard write locks, then publishes a cleared notification.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns>Whether to raise property changes for the clear.</returns>
    internal static bool Clear<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        var locks = state.Locks;
        QuaternaryShardHelpers.EnterAllWriteLocks(locks);
        try
        {
            ThrowIfDisposed(state);
            for (var i = 0; i < FixedShardCount; i++)
            {
                state.Quads[i].Clear();
            }

            SyncShardCounts(state);
            ClearIndices(state);
            PublishLocked(state, 0, CacheAction.Cleared, default);
            return state.DeferralDepth == 0;
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(locks);
        }
    }

    /// <summary>Disposes the shards and completes the notification stream once; later calls do nothing.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <returns><see langword="true"/> when this call performed the disposal.</returns>
    internal static bool Dispose<TItem, TValue>(QuaternaryState<TItem, TValue> state)
        where TItem : notnull
    {
        if (Interlocked.Exchange(ref state.Disposed, 1) != 0)
        {
            return false;
        }

        var locks = state.Locks;
        QuaternaryShardHelpers.EnterAllWriteLocks(locks);
        try
        {
            for (var i = 0; i < FixedShardCount; i++)
            {
                state.Quads[i].Dispose();
            }

            ClearIndices(state);
        }
        finally
        {
            QuaternaryShardHelpers.ExitAllWriteLocks(locks);
        }

        _ = Volatile.Read(ref state.EventChannel)?.Writer.TryComplete();
        return true;
    }

    /// <summary>Advances the version for one change and reports whether the change must be queued for observers.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="state">The collection state.</param>
    /// <param name="shard">The shard whose write lock the caller holds, or a negative value when no shard lock is held.</param>
    /// <param name="version">Receives the observed-change version to stamp on the notification; zero when nobody is listening.</param>
    /// <returns><see langword="true"/> when someone is listening and a notification must be queued.</returns>
    /// <remarks>Changes nobody observes are counted on the shard's own cache line, so writers on different shards share no
    /// written memory. Changes someone observes take a number from the shared counter, which gives notifications a total order.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool BeginPublish<TItem, TValue>(QuaternaryState<TItem, TValue> state, int shard, out long version)
        where TItem : notnull
    {
        var observed = HasChangeObservers(state);
        if (observed || shard < 0)
        {
            version = Interlocked.Increment(ref state.Version);
        }
        else
        {
            state.Shards[shard].BumpVersion();
            version = 0;
        }

        return observed;
    }

    /// <summary>Rethrows a captured exception with its original stack trace.</summary>
    /// <param name="failure">The captured exception.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Rethrow(Exception failure) => ExceptionDispatchInfo.Capture(failure).Throw();

    /// <summary>Adds a value to every index, continuing past an index whose key selector throws.</summary>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="indexes">The registered indexes.</param>
    /// <param name="item">The value that was added.</param>
    /// <returns>The first exception thrown, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception? IndexAddedSlow<TValue>(ISecondaryIndex<TValue>[] indexes, TValue item)
    {
        Exception? failure = null;
        for (var i = 0; i < indexes.Length; i++)
        {
            try
            {
                indexes[i].OnAdded(item);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failure ??= ex;
            }
        }

        return failure;
    }

    /// <summary>Removes a value from every index, continuing past an index whose key selector throws.</summary>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="indexes">The registered indexes.</param>
    /// <param name="item">The value that was removed.</param>
    /// <returns>The first exception thrown, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception? IndexRemovedSlow<TValue>(ISecondaryIndex<TValue>[] indexes, TValue item)
    {
        Exception? failure = null;
        for (var i = 0; i < indexes.Length; i++)
        {
            try
            {
                indexes[i].OnRemoved(item);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failure ??= ex;
            }
        }

        return failure;
    }

    /// <summary>Replaces a value in every index, continuing past an index whose key selector throws.</summary>
    /// <typeparam name="TValue">The secondary index value type.</typeparam>
    /// <param name="indexes">The registered indexes.</param>
    /// <param name="previous">The value that was replaced.</param>
    /// <param name="item">The value that replaced it.</param>
    /// <returns>The first exception thrown, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception? IndexReplacedSlow<TValue>(ISecondaryIndex<TValue>[] indexes, TValue previous, TValue item)
    {
        var removal = IndexRemovedSlow(indexes, previous);
        var addition = IndexAddedSlow(indexes, item);
        return removal ?? addition;
    }

    /// <summary>Throws the exception for use after disposal.</summary>
    /// <param name="objectName">The name of the disposed collection type.</param>
    /// <exception cref="ObjectDisposedException">Always thrown.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowObjectDisposed(string objectName) => throw new ObjectDisposedException(objectName);
}
