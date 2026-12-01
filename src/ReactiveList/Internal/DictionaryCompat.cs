// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Updates dictionaries without a second lookup when the runtime supports it.</summary>
internal static class DictionaryCompat
{
    /// <summary>Gets a value or adds a new one when the key is missing.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="dictionary">The entries.</param>
    /// <param name="key">The key to look up.</param>
    /// <returns>The existing or newly added value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static TValue GetOrAdd<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key)
        where TKey : notnull
        where TValue : class, new()
    {
#if NETFRAMEWORK
        if (!dictionary.TryGetValue(key, out var value))
        {
            value = new();
            dictionary.Add(key, value);
        }

        return value;
#else
        return CollectionsMarshal.GetValueRefOrAddDefault(dictionary, key, out _) ??= new();
#endif
    }

    /// <summary>Increments a key's count, starting from zero if the key is missing.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <param name="counts">The counts.</param>
    /// <param name="key">The key to count.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Increment<TKey>(Dictionary<TKey, int> counts, TKey key)
        where TKey : notnull
    {
#if NETFRAMEWORK
        counts[key] = counts.TryGetValue(key, out var count) ? count + 1 : 1;
#else
        CollectionsMarshal.GetValueRefOrAddDefault(counts, key, out _)++;
#endif
    }

    /// <summary>Consumes one occurrence from the requested counts.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <param name="counts">The temporary counts for one removal operation.</param>
    /// <param name="key">The key to check.</param>
    /// <returns>Whether there was a remaining occurrence.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryConsume<TKey>(Dictionary<TKey, int> counts, TKey key)
        where TKey : notnull
    {
#if NETFRAMEWORK
        if (!counts.TryGetValue(key, out var count) || count == 0)
        {
            return false;
        }

        counts[key] = count - 1;
#else
        ref var count = ref CollectionsMarshal.GetValueRefOrNullRef(counts, key);
        if (Unsafe.IsNullRef(ref count) || count == 0)
        {
            return false;
        }

        count--;
#endif
        return true;
    }
}
