// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Reads the value stored under one key of a dictionary.</summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TValue">The value type.</typeparam>
/// <param name="Dictionary">The dictionary.</param>
/// <param name="Key">The key.</param>
/// <param name="Accept">A filter the entry must pass, or <see langword="null"/>.</param>
internal sealed record LiveKeyReader<TKey, TValue>(
    IQuaternaryDictionary<TKey, TValue> Dictionary,
    TKey Key,
    Func<KeyValuePair<TKey, TValue>, bool>? Accept)
    where TKey : notnull
{
    /// <summary>Reads the value with a keyed lookup.</summary>
    /// <returns>The value, or an absent marker when the key is missing or the entry fails the filter.</returns>
    internal LiveValue<TValue> Read() =>
        Dictionary.TryGetValue(Key, out var value) && (Accept is null || Accept(new(Key, value)))
            ? new(true, value)
            : new(false, default);
}
