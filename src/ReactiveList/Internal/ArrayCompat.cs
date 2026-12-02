// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Provides array operations that need a different implementation on .NET Framework.</summary>
internal static class ArrayCompat
{
    /// <summary>Creates an array whose every element the caller writes before the array is read or returned.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="length">The number of elements.</param>
    /// <returns>An array that may hold old memory until the caller fills it. Arrays of references are always cleared.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T[] AllocateForFullOverwrite<T>(int length) =>
#if NETFRAMEWORK
        new T[length];
#else
        GC.AllocateUninitializedArray<T>(length);
#endif
}
