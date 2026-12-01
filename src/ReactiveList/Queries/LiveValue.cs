// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The value stored under a key at one moment, or the fact that the key is absent.</summary>
/// <typeparam name="TValue">The value type.</typeparam>
/// <param name="Found">Whether the key was present.</param>
/// <param name="Value">The value, which is the default when the key was absent.</param>
[System.Diagnostics.DebuggerDisplay("LiveValue: Found = {Found}, Value = {Value}")]
public readonly record struct LiveValue<TValue>(bool Found, TValue? Value);
