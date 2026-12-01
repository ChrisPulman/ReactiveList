// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Pairs a registered secondary index with its name.</summary>
/// <typeparam name="TValue">The secondary index value type.</typeparam>
/// <param name="Name">The index name.</param>
/// <param name="Index">The index.</param>
internal readonly record struct IndexEntry<TValue>(string Name, ISecondaryIndex<TValue> Index);
