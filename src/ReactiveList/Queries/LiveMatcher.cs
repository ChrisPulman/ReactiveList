// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>Tests source items against a query and an optional extra condition.</summary>
/// <typeparam name="TRaw">The source item type.</typeparam>
/// <typeparam name="T">The item type the query exposes.</typeparam>
internal sealed class LiveMatcher<TRaw, T>
    where TRaw : notnull
    where T : notnull
{
    /// <summary>The recorded filters and projections.</summary>
    private readonly LiveTryMap<TRaw, T> _map;

    /// <summary>The extra condition on the exposed item, or <see langword="null"/>.</summary>
    private readonly Func<T, bool>? _extra;

    /// <summary>Initializes a new instance of the <see cref="LiveMatcher{TRaw, T}"/> class.</summary>
    /// <param name="map">The recorded filters and projections.</param>
    /// <param name="extra">The extra condition on the exposed item, or <see langword="null"/>.</param>
    internal LiveMatcher(LiveTryMap<TRaw, T> map, Func<T, bool>? extra)
    {
        _map = map;
        _extra = extra;
    }

    /// <summary>Tests a source item.</summary>
    /// <param name="raw">The source item.</param>
    /// <returns><see langword="true"/> when the item belongs in the query and meets the extra condition.</returns>
    internal bool Matches(TRaw raw) => _map(raw, out var value) && (_extra is null || _extra(value));
}
