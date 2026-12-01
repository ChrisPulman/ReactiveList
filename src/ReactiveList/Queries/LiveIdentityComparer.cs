// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Treats two source items as the same occurrence: by reference for reference types, and by value for value types.</summary>
/// <typeparam name="T">The source item type.</typeparam>
/// <param name="valueComparer">Compares value types.</param>
internal sealed class LiveIdentityComparer<T>(IEqualityComparer<T> valueComparer) : IEqualityComparer<T>
    where T : notnull
{
    /// <inheritdoc/>
    public bool Equals(T? x, T? y) =>
        typeof(T).IsValueType ? valueComparer.Equals(x!, y!) : ReferenceEquals(x, y);

    /// <inheritdoc/>
    public int GetHashCode(T obj) =>
        typeof(T).IsValueType ? valueComparer.GetHashCode(obj) : RuntimeHelpers.GetHashCode(obj);
}
