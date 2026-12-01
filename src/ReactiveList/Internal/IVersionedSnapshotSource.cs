// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>A source that can copy its items together with the exact version the copy corresponds to.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal interface IVersionedSnapshotSource<T>
{
    /// <summary>Gets the version of the notification the source is delivering to observers right now.</summary>
    /// <remarks>Only meaningful when read synchronously from inside an observer callback of the source's stream.</remarks>
    long NotificationVersion { get; }

    /// <summary>Copies every item and reports the version of that copy.</summary>
    /// <param name="version">The source version the copy corresponds to.</param>
    /// <returns>The items. A notification whose version is at most <paramref name="version"/> is already reflected in them.</returns>
    T[] CopyVersioned(out long version);
}
