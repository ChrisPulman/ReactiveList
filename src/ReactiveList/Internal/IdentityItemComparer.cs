// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Treats two items as the same key the way <see cref="ItemComparison.SameItem{T}"/> does: by reference for reference types and by value for value types.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class IdentityItemComparer<T> : IEqualityComparer<ItemKey<T>>
{
    /// <summary>Gets the shared instance.</summary>
    internal static IdentityItemComparer<T> Instance { get; } = new();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(ItemKey<T> x, ItemKey<T> y) => ItemComparison.SameItem(x.Value, y.Value);

    /// <inheritdoc/>
    public int GetHashCode(ItemKey<T> obj) =>
        typeof(T).IsValueType
            ? EqualityComparer<T>.Default.GetHashCode(obj.Value!)
            : RuntimeHelpers.GetHashCode(obj.Value);
}
