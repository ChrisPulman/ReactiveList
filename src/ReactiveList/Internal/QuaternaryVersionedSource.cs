// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Exposes the versioned snapshot members of a quaternary collection through <see cref="IVersionedSnapshotSource{T}"/>.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <typeparam name="TValue">The secondary index value type of the collection.</typeparam>
/// <param name="owner">The collection to read.</param>
internal sealed class QuaternaryVersionedSource<TItem, TValue>(QuaternaryBase<TItem, TValue> owner) : IVersionedSnapshotSource<TItem>
    where TItem : notnull
{
    /// <inheritdoc/>
    public long NotificationVersion
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => owner.NotificationVersion;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TItem[] CopyVersioned(out long version) => owner.CopyVersioned(out version);
}
