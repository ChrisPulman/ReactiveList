// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>A query paired with the LINQ expression it must agree with.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Name">The name shown when the query disagrees.</param>
/// <param name="Build">Builds the view from a live query.</param>
/// <param name="Expect">Computes the expected items from the source items.</param>
/// <param name="Key">The sort key of the query, or <see langword="null"/> when the query is unordered.</param>
/// <param name="Windowed">Whether the query skips or takes items.</param>
/// <param name="Id">The identity of an item.</param>
/// <param name="TotalOrder">Whether the ordering ends in the identity, so the result has one possible sequence even over an unordered source.</param>
internal sealed record LiveQueryCase<T>(
    string Name,
    Func<LiveQuery<T>, LiveView<T>> Build,
    Func<T[], IEnumerable<T>> Expect,
    Func<T, long>? Key,
    bool Windowed,
    Func<T, long> Id,
    bool TotalOrder = false)
    where T : notnull;
