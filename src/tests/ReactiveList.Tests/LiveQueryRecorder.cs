// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Records everything an observable delivers, safely across threads.</summary>
/// <typeparam name="T">The value type.</typeparam>
internal sealed class LiveQueryRecorder<T> : IObserver<T>
{
    /// <summary>Guards the recorded state.</summary>
    private readonly Lock _gate = new();

    /// <summary>The delivered values.</summary>
    private readonly List<T> _values = [];

    /// <summary>Whether completion was delivered.</summary>
    private bool _completed;

    /// <summary>The delivered error, if any.</summary>
    private Exception? _error;

    /// <summary>Gets a copy of the delivered values.</summary>
    internal T[] Values
    {
        get
        {
            lock (_gate)
            {
                return [.. _values];
            }
        }
    }

    /// <summary>Gets a value indicating whether completion was delivered.</summary>
    internal bool Completed
    {
        get
        {
            lock (_gate)
            {
                return _completed;
            }
        }
    }

    /// <summary>Gets the delivered error, if any.</summary>
    internal Exception? Error
    {
        get
        {
            lock (_gate)
            {
                return _error;
            }
        }
    }

    /// <summary>Gets the most recent value, or the default when nothing was delivered.</summary>
    internal T? Last
    {
        get
        {
            lock (_gate)
            {
                return _values.Count == 0 ? default : _values[^1];
            }
        }
    }

    /// <inheritdoc/>
    public void OnNext(T value)
    {
        lock (_gate)
        {
            _values.Add(value);
        }
    }

    /// <inheritdoc/>
    public void OnError(Exception error)
    {
        lock (_gate)
        {
            _error = error;
        }
    }

    /// <inheritdoc/>
    public void OnCompleted()
    {
        lock (_gate)
        {
            _completed = true;
        }
    }

    /// <summary>Tells whether any two consecutive delivered values are equal.</summary>
    /// <returns><see langword="true"/> when a value repeats the one before it.</returns>
    internal bool HasConsecutiveDuplicates()
    {
        var values = Values;
        for (var i = 1; i < values.Length; i++)
        {
            if (EqualityComparer<T>.Default.Equals(values[i], values[i - 1]))
            {
                return true;
            }
        }

        return false;
    }
}
