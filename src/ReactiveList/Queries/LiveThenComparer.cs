// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Orders items by one comparer and breaks ties with another.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class LiveThenComparer<T> : IComparer<T>
{
    /// <summary>The primary comparer.</summary>
    private readonly IComparer<T> _first;

    /// <summary>The comparer that breaks ties.</summary>
    private readonly IComparer<T> _second;

    /// <summary>Initializes a new instance of the <see cref="LiveThenComparer{T}"/> class.</summary>
    /// <param name="first">The primary comparer.</param>
    /// <param name="second">The comparer that breaks ties.</param>
    internal LiveThenComparer(IComparer<T> first, IComparer<T> second)
    {
        _first = first;
        _second = second;
    }

    /// <inheritdoc/>
    public int Compare(T? x, T? y)
    {
        var result = _first.Compare(x!, y!);
        return result != 0 ? result : _second.Compare(x!, y!);
    }
}
