// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Summarizes how a batch of items was partitioned across quaternary shards.</summary>
/// <param name="ItemCount">The total number of items partitioned.</param>
/// <param name="ActiveShardMask">A bitmask indicating which shards received at least one item.</param>
internal readonly record struct ShardPartitionSummary(int ItemCount, int ActiveShardMask)
{
    /// <summary>Determines whether the specified shard index received at least one item.</summary>
    /// <param name="shardIndex">The zero-based shard index.</param>
    /// <returns><see langword="true"/> when the shard has at least one partitioned item; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasItemsForShard(int shardIndex) => (ActiveShardMask & (1 << shardIndex)) != 0;
}
