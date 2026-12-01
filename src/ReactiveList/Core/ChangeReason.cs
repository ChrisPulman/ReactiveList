// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Core;
#else
namespace ReactiveList.Core;
#endif
/// <summary>Specifies the reason for a change in a reactive collection.</summary>
/// <remarks>
/// This enumeration provides a unified change reason type compatible with DynamicData patterns.
/// Use this to identify the type of modification that occurred in a collection.
/// </remarks>
public enum ChangeReason
{
    /// <summary>An item was added to the collection.</summary>
    Add = 0,

    /// <summary>An item was removed from the collection.</summary>
    Remove = 1,

    /// <summary>An item was updated/replaced in the collection.</summary>
    Update = 2,

    /// <summary>An item was moved to a different position in the collection.</summary>
    Move = 3,

    /// <summary>An item was refreshed (re-evaluated without modification).</summary>
    Refresh = 4,

    /// <summary>The collection was cleared of all items.</summary>
    Clear = 5,
}
