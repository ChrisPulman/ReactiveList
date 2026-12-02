// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>The operator combinations the model tests run, each with its LINQ equivalent.</summary>
internal static class LiveQueryCases
{
    /// <summary>Weights a primary sort key above a secondary one.</summary>
    internal const long Weight = 10;

    /// <summary>Separates the rank from the identity in a combined key.</summary>
    internal const long IdSpan = 1_000_000;

    /// <summary>The number of items a window skips.</summary>
    internal const int SkipCount = 1;

    /// <summary>The number of items a window takes.</summary>
    internal const int TakeCount = 3;

    /// <summary>The number of items a window with no ordering takes.</summary>
    internal const int ShortTakeCount = TestData.TestValueTwo;

    /// <summary>The tag some queries exclude.</summary>
    internal const int ExcludedTag = TestData.TestValueTwo;

    /// <summary>The queries over item sources.</summary>
    internal static readonly IReadOnlyList<LiveQueryCase<LiveQueryRow>> Rows =
    [
        new("where", static q => q.Where(static r => r.Tag != 0).ToView(Sequencer.Immediate, 0), static s => s.Where(static r => r.Tag != 0), null, false, static r => r.Id),
        new("orderBy", static q => q.OrderBy(static r => r.Rank).ToView(Sequencer.Immediate, 0), static s => s.OrderBy(static r => r.Rank), static r => r.Rank, false, static r => r.Id),
        new(
            "where orderByDescending thenBy",
            static q => q.Where(static r => r.Tag != 1).OrderByDescending(static r => r.Rank).ThenBy(static r => r.Tag).ToView(Sequencer.Immediate, 0),
            static s => s.Where(static r => r.Tag != 1).OrderByDescending(static r => r.Rank).ThenBy(static r => r.Tag),
            static r => (-r.Rank * Weight) + r.Tag,
            false,
            static r => r.Id),
        new(
            "orderBy thenByDescending",
            static q => q.OrderBy(static r => r.Tag).ThenByDescending(static r => r.Rank).ToView(Sequencer.Immediate, 0),
            static s => s.OrderBy(static r => r.Tag).ThenByDescending(static r => r.Rank),
            static r => (r.Tag * Weight) - r.Rank,
            false,
            static r => r.Id),
        new(
            "orderBy skip take",
            static q => q.OrderBy(static r => r.Rank).Skip(SkipCount).Take(TakeCount).ToView(Sequencer.Immediate, 0),
            static s => s.OrderBy(static r => r.Rank).Skip(SkipCount).Take(TakeCount),
            static r => r.Rank,
            true,
            static r => r.Id),
        new(
            "orderBy thenBy id skip take",
            static q => q.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(SkipCount).Take(TakeCount).ToView(Sequencer.Immediate, 0),
            static s => s.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(SkipCount).Take(TakeCount),
            static r => (r.Rank * IdSpan) + r.Id,
            true,
            static r => r.Id,
            true),
        new(
            "where orderBy thenBy id skip take select",
            static q => q.Where(static r => r.Tag != ExcludedTag).OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(SkipCount).Take(TakeCount)
                .Select(static r => r with { Tag = r.Tag + 1 }).ToView(Sequencer.Immediate, 0),
            static s => s.Where(static r => r.Tag != ExcludedTag).OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Skip(SkipCount).Take(TakeCount)
                .Select(static r => r with { Tag = r.Tag + 1 }),
            null,
            true,
            static r => r.Id,
            true),
        new(
            "orderBy take skip",
            static q => q.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Take(TakeCount + 1).Skip(SkipCount).ToView(Sequencer.Immediate, 0),
            static s => s.OrderBy(static r => r.Rank).ThenBy(static r => r.Id).Take(TakeCount + 1).Skip(SkipCount),
            null,
            true,
            static r => r.Id,
            true),
        new(
            "skip take",
            static q => q.Skip(SkipCount).Take(ShortTakeCount).ToView(Sequencer.Immediate, 0),
            static s => s.Skip(SkipCount).Take(ShortTakeCount),
            null,
            true,
            static r => r.Id),
        new("take", static q => q.Take(TakeCount).ToView(Sequencer.Immediate, 0), static s => s.Take(TakeCount), null, true, static r => r.Id),
        new(
            "where select",
            static q => q.Where(static r => r.Tag != ExcludedTag).Select(static r => r with { Rank = r.Rank + 1 }).ToView(Sequencer.Immediate, 0),
            static s => s.Where(static r => r.Tag != ExcludedTag).Select(static r => r with { Rank = r.Rank + 1 }),
            null,
            false,
            static r => r.Id),
    ];

    /// <summary>The queries over dictionary entries.</summary>
    internal static readonly IReadOnlyList<LiveQueryCase<KeyValuePair<int, LiveQueryRow>>> Entries =
    [
        new(
            "where",
            static q => q.Where(static kv => kv.Value.Tag != 0).ToView(Sequencer.Immediate, 0),
            static s => s.Where(static kv => kv.Value.Tag != 0),
            null,
            false,
            static kv => kv.Key),
        new(
            "orderBy",
            static q => q.OrderBy(static kv => kv.Value.Rank).ToView(Sequencer.Immediate, 0),
            static s => s.OrderBy(static kv => kv.Value.Rank),
            static kv => kv.Value.Rank,
            false,
            static kv => kv.Key),
        new(
            "orderByDescending skip take",
            static q => q.OrderByDescending(static kv => kv.Value.Rank).Skip(SkipCount).Take(TakeCount).ToView(Sequencer.Immediate, 0),
            static s => s.OrderByDescending(static kv => kv.Value.Rank).Skip(SkipCount).Take(TakeCount),
            static kv => -kv.Value.Rank,
            true,
            static kv => kv.Key),
        new(
            "orderBy thenBy key skip take",
            static q => q.OrderBy(static kv => kv.Value.Rank).ThenBy(static kv => kv.Key).Skip(SkipCount).Take(TakeCount).ToView(Sequencer.Immediate, 0),
            static s => s.OrderBy(static kv => kv.Value.Rank).ThenBy(static kv => kv.Key).Skip(SkipCount).Take(TakeCount),
            null,
            true,
            static kv => kv.Key,
            true),
        new(
            "where select",
            static q => q.Where(static kv => kv.Value.Tag != ExcludedTag).Select(Bump).ToView(Sequencer.Immediate, 0),
            static s => s.Where(static kv => kv.Value.Tag != ExcludedTag).Select(Bump),
            null,
            false,
            static kv => kv.Key),
    ];

    /// <summary>Raises the rank of an entry by one.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The entry with the raised rank.</returns>
    private static KeyValuePair<int, LiveQueryRow> Bump(KeyValuePair<int, LiveQueryRow> entry) =>
        new(entry.Key, entry.Value with { Rank = entry.Value.Rank + 1 });
}
