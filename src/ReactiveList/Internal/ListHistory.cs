// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>The items of the last change that replaced a history, kept so a history mirror created later can show them.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>Only the fields a history needs are stored, and an unchanged array is not written again, so recording a single-item change costs no write barrier.</remarks>
internal record struct ListHistory<T>
{
    /// <summary>The kind of the recorded change.</summary>
    private ListChangeKind _kind;

    /// <summary>The single item of the recorded change.</summary>
    private T? _item;

    /// <summary>The items the recorded change added.</summary>
    private T[]? _added;

    /// <summary>The items the recorded change removed.</summary>
    private T[]? _removed;

    /// <summary>Gets the kind of the recorded change, or <see cref="ListChangeKind.None"/> before any change was recorded.</summary>
    public readonly ListChangeKind Kind => _kind;

    /// <summary>Records the history-relevant parts of a change.</summary>
    /// <param name="change">The change.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Record(in ListChange<T> change)
    {
        _kind = change.Kind;
        _item = change.Item;
        if (_added is not null || change.Added is not null)
        {
            _added = change.Added;
        }

        if (_removed is not null || change.Removed is not null)
        {
            _removed = change.Removed;
        }
    }

    /// <summary>Describes the recorded change again.</summary>
    /// <returns>A change that carries the kind, item and arrays that were recorded.</returns>
    internal readonly ListChange<T> ToChange() => new(_kind, 0, _item, default, _added, _removed, -1, -1, null);
}
