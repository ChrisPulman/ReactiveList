// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Enumerates an immutable snapshot array; the exact sealed type lets the JIT devirtualize and inline the calls of a <see langword="foreach"/>.</summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class SnapshotArrayEnumerator<T> : IEnumerator<T>
{
    /// <summary>The snapshot, which is never modified.</summary>
    private readonly T[] _snapshot;

    /// <summary>The index of the current element, or -1 before the first and the length after the last.</summary>
    private int _index = -1;

    /// <summary>Initializes a new instance of the <see cref="SnapshotArrayEnumerator{T}"/> class.</summary>
    /// <param name="snapshot">The immutable snapshot to enumerate.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SnapshotArrayEnumerator(T[] snapshot) => _snapshot = snapshot;

    /// <inheritdoc/>
    public T Current
    {
        get
        {
            var snapshot = _snapshot;
            var index = _index;
            return (uint)index < (uint)snapshot.Length ? snapshot[index] : ThrowNotPositioned();
        }
    }

    /// <inheritdoc/>
    object? IEnumerator.Current => Current;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        var next = _index + 1;
        if ((uint)next < (uint)_snapshot.Length)
        {
            _index = next;
            return true;
        }

        _index = _snapshot.Length;
        return false;
    }

    /// <inheritdoc/>
    public void Reset() => _index = -1;

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    /// <summary>Throws the exception for reading the current element before the first or after the last.</summary>
    /// <returns>Never returns.</returns>
    /// <exception cref="InvalidOperationException">Always thrown.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T ThrowNotPositioned() => throw new InvalidOperationException("The enumerator is not positioned on an element.");
}
