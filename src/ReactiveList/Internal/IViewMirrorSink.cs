// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Receives the structural changes a <see cref="ViewChangeBuffer{T}"/> applied to its source mirror.</summary>
/// <typeparam name="T">The source item type.</typeparam>
internal interface IViewMirrorSink<T>
    where T : notnull
{
    /// <summary>The mirror is about to apply one notification that changes several items.</summary>
    /// <param name="size">The number of items the notification carries.</param>
    void BatchStarted(int size);

    /// <summary>The mirror finished applying the notification announced by <see cref="BatchStarted"/>.</summary>
    void BatchEnded();

    /// <summary>Items were inserted into the mirror.</summary>
    /// <param name="index">The index of the first inserted item.</param>
    /// <param name="count">The number of inserted items.</param>
    void ItemsInserted(int index, int count);

    /// <summary>One item was removed from the mirror.</summary>
    /// <param name="index">The index the item occupied before removal.</param>
    /// <param name="item">The removed item.</param>
    void ItemRemoved(int index, T item);

    /// <summary>One item in the mirror was replaced.</summary>
    /// <param name="index">The index of the replaced item.</param>
    /// <param name="previous">The item that was replaced.</param>
    /// <param name="current">The replacement item.</param>
    void ItemReplaced(int index, T previous, T current);

    /// <summary>One item in the mirror moved.</summary>
    /// <param name="oldIndex">The previous index.</param>
    /// <param name="newIndex">The new index.</param>
    /// <param name="item">The moved item.</param>
    void ItemMoved(int oldIndex, int newIndex, T item);

    /// <summary>One item in the mirror was refreshed in place.</summary>
    /// <param name="index">The index of the refreshed item.</param>
    /// <param name="item">The refreshed item.</param>
    void ItemRefreshed(int index, T item);

    /// <summary>The mirror was emptied.</summary>
    void MirrorCleared();

    /// <summary>The mirror was replaced wholesale and the sink must rebuild from it.</summary>
    void MirrorReset();
}
