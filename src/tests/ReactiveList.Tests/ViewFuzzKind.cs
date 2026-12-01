// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>The kinds of source mutation the view fuzz tests generate.</summary>
internal enum ViewFuzzKind
{
    /// <summary>Add one item.</summary>
    Add = 0,

    /// <summary>Add a range of items.</summary>
    AddRange = 1,

    /// <summary>Insert one item at an index.</summary>
    Insert = 2,

    /// <summary>Insert a range of items at an index.</summary>
    InsertRange = 3,

    /// <summary>Remove one item by value.</summary>
    Remove = 4,

    /// <summary>Remove one item by index.</summary>
    RemoveAt = 5,

    /// <summary>Remove an index range.</summary>
    RemoveRange = 6,

    /// <summary>Remove every item matching a predicate.</summary>
    RemoveMany = 7,

    /// <summary>Replace an item through the update API.</summary>
    Update = 8,

    /// <summary>Replace an item through the indexer.</summary>
    SetIndex = 9,

    /// <summary>Move an item between indices.</summary>
    Move = 10,

    /// <summary>Remove every item.</summary>
    Clear = 11,

    /// <summary>Replace every item.</summary>
    ReplaceAll = 12,

    /// <summary>Add and remove items inside one edit.</summary>
    Edit = 13,

    /// <summary>Remove several items by value.</summary>
    RemoveItems = 14,
}
