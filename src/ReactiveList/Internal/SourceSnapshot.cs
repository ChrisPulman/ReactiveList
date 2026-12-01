// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>The matching items read from a source together with the source size at the same moment.</summary>
/// <typeparam name="T">The projected element type.</typeparam>
/// <param name="Items">The matching items.</param>
/// <param name="SourceCount">The number of items the source held, matching or not.</param>
/// <param name="Version">The source revision the copy corresponds to.</param>
internal readonly record struct SourceSnapshot<T>(List<T> Items, int SourceCount, long Version);
