// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Captures whether a cold or replay observable synchronously emitted an initial value upon subscription.</summary>
/// <typeparam name="T">The observed value type.</typeparam>
/// <param name="HasValue"><see langword="true"/> when an initial element was observed synchronously; otherwise, <see langword="false"/>.</param>
/// <param name="Value">The initial value observed when <paramref name="HasValue"/> is <see langword="true"/>; otherwise, <see langword="default"/>.</param>
internal readonly record struct InitialEmission<T>(bool HasValue, T? Value);
