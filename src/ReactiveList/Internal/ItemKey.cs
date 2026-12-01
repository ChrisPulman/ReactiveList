// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Wraps an item so it can key a dictionary without a non-null constraint.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Value">The wrapped item.</param>
internal readonly record struct ItemKey<T>(T Value);
