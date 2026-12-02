// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <summary>A collection that can copy its items together with the version the copy corresponds to, and that publishes each change with its version.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>Use this to build a view that starts from a snapshot and then replays changes without missing or double-applying one:
/// subscribe to <see cref="VersionedStream"/>, take a snapshot with <see cref="CopyVersioned(out long)"/>, then ignore every
/// notification whose version is at most the snapshot version. Apply the remaining changes in delivery order.
/// A batch operation without an item payload requires taking a new snapshot.</remarks>
public interface IVersionedSnapshotSource<T>
    where T : notnull
{
    /// <summary>Gets an observable of change notifications, each paired with the version the change produced.</summary>
    /// <remarks>Changes made while nobody was subscribed are not replayed.</remarks>
    IObservable<VersionedNotification<T>> VersionedStream { get; }

    /// <summary>Copies every item and reports the version of that copy.</summary>
    /// <param name="version">The stream version the copy corresponds to.</param>
    /// <returns>The items. A notification whose version is at most <paramref name="version"/> is already reflected in them.</returns>
    T[] CopyVersioned(out long version);
}
