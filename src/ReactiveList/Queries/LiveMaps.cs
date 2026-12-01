// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Builds the stage delegates a query records.</summary>
internal static class LiveMaps
{
    /// <summary>Passes a source item through unchanged.</summary>
    /// <typeparam name="T">The source and exposed item type.</typeparam>
    /// <param name="raw">The source item.</param>
    /// <param name="value">Receives the item.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    internal static bool Identity<T>(T raw, out T value)
        where T : notnull
    {
        value = raw;
        return true;
    }

    /// <summary>Returns an item unchanged, as the member of a group that holds the items themselves.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="item">The item.</param>
    /// <returns>The same item that was passed in.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T Same<T>(T item) => item;

    /// <summary>Tells whether two dictionary entries have the same key.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns><see langword="true"/> when the keys are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SameKey<TKey, TValue>(KeyValuePair<TKey, TValue> left, KeyValuePair<TKey, TValue> right)
        where TKey : notnull =>
        EqualityComparer<TKey>.Default.Equals(left.Key, right.Key);

    /// <summary>Appends a filter to a stage.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="T">The exposed item type.</typeparam>
    /// <param name="inner">The stage the filter follows.</param>
    /// <param name="predicate">The predicate.</param>
    /// <returns>The extended stage.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LiveTryMap<TRaw, T> Filter<TRaw, T>(LiveTryMap<TRaw, T> inner, Func<T, bool> predicate)
        where TRaw : notnull
        where T : notnull =>
        new LiveFilterStage<TRaw, T>(inner, predicate).TryMap;

    /// <summary>Appends a projection to a stage.</summary>
    /// <typeparam name="TRaw">The source item type.</typeparam>
    /// <typeparam name="TMid">The item type the stage exposes.</typeparam>
    /// <typeparam name="T">The projected item type.</typeparam>
    /// <param name="inner">The stage the projection follows.</param>
    /// <param name="selector">The projection.</param>
    /// <returns>The extended stage.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LiveTryMap<TRaw, T> Select<TRaw, TMid, T>(LiveTryMap<TRaw, TMid> inner, Func<TMid, T> selector)
        where TRaw : notnull
        where TMid : notnull
        where T : notnull =>
        new LiveSelectStage<TRaw, TMid, T>(inner, selector).TryMap;
}
