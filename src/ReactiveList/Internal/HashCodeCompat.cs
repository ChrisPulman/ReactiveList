// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Combines an array identity and count for equality hashes.</summary>
internal static class HashCodeCompat
{
    /// <summary>Combines a source array and count while keeping the caller's legacy hash formula.</summary>
    /// <typeparam name="T">The array element type.</typeparam>
    /// <param name="items">The source array, if any.</param>
    /// <param name="count">The number of items.</param>
    /// <param name="legacyMultiplier">The multiplier used on .NET Framework.</param>
    /// <returns>The combined hash code.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CombineArrayAndCount<T>(T[]? items, int count, int legacyMultiplier = 1) =>
#if NETFRAMEWORK
        unchecked(((items?.GetHashCode() ?? 0) * legacyMultiplier) ^ count);
#else
        HashCode.Combine(items, count);
#endif
}
