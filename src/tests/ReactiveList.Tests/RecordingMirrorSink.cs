// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Records the structural changes a <see cref="ViewChangeBuffer{T}"/> reports.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class RecordingMirrorSink<T> : IViewMirrorSink<T>
    where T : notnull
{
    /// <summary>Gets the recorded events in order.</summary>
    internal List<string> Events { get; } = [];

    /// <summary>Gets or sets an action that runs while a rebuild is reported.</summary>
    internal Action? OnReset { get; set; }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchStarted(int size)
    {
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BatchEnded()
    {
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemsInserted(int index, int count) => Events.Add($"insert:{index}:{count}");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemRemoved(int index, T item) => Events.Add($"remove:{index}");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemReplaced(int index, T previous, T current) => Events.Add($"replace:{index}");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemMoved(int oldIndex, int newIndex, T item) => Events.Add($"move:{oldIndex}:{newIndex}");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ItemRefreshed(int index, T item) => Events.Add($"refresh:{index}");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MirrorCleared() => Events.Add("clear");

    /// <inheritdoc/>
    public void MirrorReset()
    {
        Events.Add("reset");
        OnReset?.Invoke();
    }
}
