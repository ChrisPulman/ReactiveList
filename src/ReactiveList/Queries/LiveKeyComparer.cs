// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Orders items by a key taken from each item.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <typeparam name="TKey">The sort key type.</typeparam>
internal sealed class LiveKeyComparer<T, TKey> : IComparer<T>
    where T : notnull
{
    /// <summary>Takes the sort key from an item.</summary>
    private readonly Func<T, TKey> _keySelector;

    /// <summary>Compares two sort keys.</summary>
    private readonly IComparer<TKey> _keyComparer;

    /// <summary>Whether larger keys come first.</summary>
    private readonly bool _descending;

    /// <summary>Initializes a new instance of the <see cref="LiveKeyComparer{T, TKey}"/> class.</summary>
    /// <param name="keySelector">Takes the sort key from an item.</param>
    /// <param name="keyComparer">Compares two sort keys, or <see langword="null"/> for the default comparer.</param>
    /// <param name="descending">Whether larger keys come first.</param>
    internal LiveKeyComparer(Func<T, TKey> keySelector, IComparer<TKey>? keyComparer, bool descending)
    {
        _keySelector = keySelector;
        _keyComparer = keyComparer ?? Comparer<TKey>.Default;
        _descending = descending;
    }

    /// <inheritdoc/>
    public int Compare(T? x, T? y)
    {
        var left = _keySelector(x!);
        var right = _keySelector(y!);
        return _descending ? _keyComparer.Compare(right, left) : _keyComparer.Compare(left, right);
    }
}
