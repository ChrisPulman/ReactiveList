// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Enumerates a point-in-time copy held in a pooled array and returns the array when disposed.</summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class PooledSnapshotEnumerator<T> : IEnumerator<T>
{
    /// <summary>The number of valid elements in the buffer.</summary>
    private readonly int _count;

    /// <summary>The pooled array holding the snapshot, or <see langword="null"/> once disposed.</summary>
    private T[]? _buffer;

    /// <summary>The index of the current element.</summary>
    private int _index = -1;

    /// <summary>Initializes a new instance of the <see cref="PooledSnapshotEnumerator{T}"/> class.</summary>
    /// <param name="buffer">A rented array that this enumerator owns.</param>
    /// <param name="count">The number of valid elements in <paramref name="buffer"/>.</param>
    internal PooledSnapshotEnumerator(T[] buffer, int count)
    {
        _buffer = buffer;
        _count = count;
    }

    /// <inheritdoc/>
    public T Current => _buffer is { } buffer && (uint)_index < (uint)_count ? buffer[_index] : default!;

    /// <inheritdoc/>
    object? IEnumerator.Current => Current;

    /// <inheritdoc/>
    public bool MoveNext()
    {
        if (_buffer is null || _index + 1 >= _count)
        {
            _index = _count;
            return false;
        }

        _index++;
        return true;
    }

    /// <inheritdoc/>
    public void Reset() => _index = -1;

    /// <inheritdoc/>
    public void Dispose()
    {
        var buffer = _buffer;
        if (buffer is null)
        {
            return;
        }

        _buffer = null;
        ArrayPool<T>.Shared.Return(buffer, clearArray: ArrayPoolClearHelper.IsReferenceOrContainsReferences<T>());
    }
}
