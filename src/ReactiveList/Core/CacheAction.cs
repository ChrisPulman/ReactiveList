// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Core;
#else
namespace ReactiveList.Core;
#endif
/// <summary>Specifies the type of action performed on a cache entry.</summary>
/// <remarks>Use this enumeration to indicate the nature of a cache operation, such as when an entry is added,
/// removed, updated, cleared, evicted, or when a batch operation is performed. This can be useful for event handling,
/// logging, or auditing cache changes.</remarks>
public enum CacheAction
{
    /// <summary>Gets or sets the date and time when the entity was added.</summary>
    Added = 0,

    /// <summary>Gets or sets a value indicating whether the item has been removed.</summary>
    Removed = 1,

    /// <summary>Gets or sets the date and time when the entity was last updated.</summary>
    Updated = 2,

    /// <summary>Indicates whether the item has been moved from its original location.</summary>
    Moved = 3,

    /// <summary>Gets or sets a value indicating whether the data has been refreshed.</summary>
    Refreshed = 4,

    /// <summary>Indicates that the item has been cleared and is no longer in use.</summary>
    Cleared = 5,

    /// <summary>Represents an operation that can be executed as part of a batch process.</summary>
    /// <remarks>Use this type to group multiple operations together for collective execution, which can
    /// improve performance and ensure consistency. The specific behavior and requirements of a batch operation depend
    /// on the implementation.</remarks>
    BatchOperation = 6,

    /// <summary>Represents a batch addition operation where multiple items are added at once.</summary>
    BatchAdded = 7,

    /// <summary>Represents a batch removal operation where multiple items are removed at once.</summary>
    BatchRemoved = 8,

    /// <summary>
    /// Replaces all contents with the snapshot in the batch, which may be empty. A list raises it when a deferral ends and the
    /// contents changed, and on the versioned stream (without a snapshot) after a replace, an edit, a silent clear or a removal
    /// by predicate. A consumer that sees it without a snapshot must copy the source again.
    /// </summary>
    Reset = 9,
}
