// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <summary>A change notification together with the collection version the change produced.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Notification">The change notification.</param>
/// <param name="Version">The collection version right after the change.</param>
[System.Diagnostics.DebuggerDisplay("Version = {Version}")]
public readonly record struct VersionedNotification<T>(CacheNotify<T> Notification, long Version);
