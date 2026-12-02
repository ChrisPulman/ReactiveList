// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Collections;
#else
namespace ReactiveList.Collections;
#endif

/// <summary>Describes how views can observe items in a reactive source.</summary>
[System.Diagnostics.DebuggerDisplay("ItemsAreImmutable = {ItemsAreImmutable}")]
public sealed class ReactiveSourceOptions
{
    /// <summary>Gets a value indicating whether items are immutable.</summary>
    /// <remarks>When true, views ignore in-place refresh notifications. Replacing an item still updates every view.</remarks>
    public bool ItemsAreImmutable { get; init; }

    /// <summary>Gets the options for a source that has not specified any.</summary>
    internal static ReactiveSourceOptions Default { get; } = new();
}
