// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>A queued notification together with the collection version its change produced.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <param name="Notification">The notification.</param>
/// <param name="Version">The version after the change.</param>
/// <param name="RequiresSnapshot">Whether a versioned observer must read a new snapshot instead of applying this payload.</param>
[System.Diagnostics.DebuggerDisplay("Version = {Version}")]
internal readonly record struct QueuedNotification<TItem>(CacheNotify<TItem> Notification, long Version, bool RequiresSnapshot = false);
