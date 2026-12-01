// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Describes a mutation of a <see cref="ReactiveList{T}"/> so its observers can be notified after the list lock is released.</summary>
internal enum ListChangeKind
{
    /// <summary>No change; used for the default value.</summary>
    None = 0,

    /// <summary>A single item was added.</summary>
    Added = 1,

    /// <summary>Several items were added.</summary>
    AddedRange = 2,

    /// <summary>A single item was removed.</summary>
    Removed = 3,

    /// <summary>Several items were removed.</summary>
    RemovedRange = 4,

    /// <summary>The list was cleared and observers are told.</summary>
    Cleared = 5,

    /// <summary>The list was cleared without telling observers other than the items mirror.</summary>
    ClearedSilent = 6,

    /// <summary>An empty list was cleared, which only resets the change history.</summary>
    HistoryReset = 7,

    /// <summary>An item was replaced.</summary>
    Updated = 8,

    /// <summary>An item was moved.</summary>
    Moved = 9,

    /// <summary>The whole contents were replaced.</summary>
    Replaced = 10,

    /// <summary>A batch edit changed the contents.</summary>
    Edited = 11,

    /// <summary>The current-items observable needs a fresh snapshot.</summary>
    Refresh = 12,

    /// <summary>The list was disposed and its streams must complete.</summary>
    Complete = 13,

    /// <summary>Changes committed during a notification deferral.</summary>
    Deferred = 14,
}
