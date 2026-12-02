// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Queries;
#else
namespace ReactiveList.Queries;
#endif

/// <summary>A read-only list of the members of one group that can be read from any thread while the group changes.</summary>
/// <typeparam name="T">The member type.</typeparam>
/// <param name="members">The group's storage, which must have been created to synchronize reads.</param>
internal sealed class LiveGroupMembers<T>(BatchObservableCollection<T> members) : IReadOnlyList<T>
{
    /// <inheritdoc/>
    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => members.ReadCount();
    }

    /// <inheritdoc/>
    public T this[int index] => members.ReadAt(index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)members.CopySnapshot()).GetEnumerator();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
