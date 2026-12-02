// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>One skip or take recorded on a query.</summary>
/// <param name="IsTake"><see langword="true"/> for a take, <see langword="false"/> for a skip.</param>
/// <param name="Value">The number of items, which is zero until a value arrives when <paramref name="Source"/> supplies it.</param>
/// <param name="Source">An observable that supplies the number of items over time, or <see langword="null"/>.</param>
internal readonly record struct LiveWindowOp(bool IsTake, int Value, IObservable<int>? Source);
