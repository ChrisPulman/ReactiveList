// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Compares dictionary entries by key and value without boxing, because the default equality of a pair that holds references allocates.</summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TValue">The value type.</typeparam>
internal sealed class KeyValueItemComparer<TKey, TValue> : IEqualityComparer<KeyValuePair<TKey, TValue>>
{
    /// <summary>Gets the shared instance.</summary>
    internal static KeyValueItemComparer<TKey, TValue> Instance { get; } = new();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(KeyValuePair<TKey, TValue> x, KeyValuePair<TKey, TValue> y) =>
        EqualityComparer<TKey>.Default.Equals(x.Key, y.Key) && EqualityComparer<TValue>.Default.Equals(x.Value, y.Value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetHashCode(KeyValuePair<TKey, TValue> obj) =>
        unchecked(((obj.Key is null ? 0 : EqualityComparer<TKey>.Default.GetHashCode(obj.Key)) * 397)
            ^ (obj.Value is null ? 0 : EqualityComparer<TValue>.Default.GetHashCode(obj.Value)));
}
