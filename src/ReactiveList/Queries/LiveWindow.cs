// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>The slice of an ordered query a view exposes.</summary>
/// <param name="Skip">The number of leading items to leave out.</param>
/// <param name="Take">The most items to expose, or -1 for all of them.</param>
/// <param name="SkipSource">An observable that supplies <paramref name="Skip"/> over time, or <see langword="null"/>.</param>
/// <param name="TakeSource">An observable that supplies <paramref name="Take"/> over time, or <see langword="null"/>.</param>
internal readonly record struct LiveWindow(int Skip, int Take, IObservable<int>? SkipSource, IObservable<int>? TakeSource)
{
    /// <summary>Gets a window that exposes every item.</summary>
    internal static LiveWindow None { get; } = new(0, -1, null, null);

    /// <summary>Gets a value indicating whether the window leaves anything out or can change.</summary>
    internal bool IsSet => Skip > 0 || Take >= 0 || SkipSource is not null || TakeSource is not null;

    /// <summary>Gets a value indicating whether a skip was recorded.</summary>
    internal bool HasSkip => Skip > 0 || SkipSource is not null;

    /// <summary>Gets a value indicating whether a take was recorded.</summary>
    internal bool HasTake => Take >= 0 || TakeSource is not null;
}
