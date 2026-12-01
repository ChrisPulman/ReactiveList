// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>A source notification retained with the source revision that produced it.</summary>
/// <typeparam name="T">The source item type.</typeparam>
/// <param name="Notification">The retained notification.</param>
/// <param name="Version">The source revision that produced the notification.</param>
internal readonly record struct PendingNotification<T>(CacheNotify<T> Notification, long Version);
