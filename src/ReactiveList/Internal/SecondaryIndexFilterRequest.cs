// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Carries the indexed source, secondary index name, and single or multiple key criteria for stream filtering.</summary>
/// <typeparam name="TSource">The sharded collection type that owns the secondary index.</typeparam>
/// <typeparam name="TIndexKey">The secondary-index key type.</typeparam>
/// <param name="Source">The indexed collection queried during stream filtering.</param>
/// <param name="IndexName">The secondary index name.</param>
/// <param name="SingleKey">The single key when filtering by one key; otherwise, <see langword="default"/>.</param>
/// <param name="Keys">The key array when filtering by multiple keys; otherwise, <see langword="null"/>.</param>
internal readonly record struct SecondaryIndexFilterRequest<TSource, TIndexKey>(
    TSource Source,
    string IndexName,
    TIndexKey? SingleKey,
    TIndexKey[]? Keys)
    where TIndexKey : notnull;
