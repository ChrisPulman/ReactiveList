// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An observable the test drives by hand, which forwards every call to its observer without any terminal-state checks.</summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class ManualObservable<T> : IObservable<T>
{
    /// <summary>The most recent observer, or <see langword="null"/> when nobody is subscribed.</summary>
    private IObserver<T>? _observer;

    /// <summary>Gets a value indicating whether an observer is subscribed.</summary>
    internal bool HasObserver => Volatile.Read(ref _observer) is not null;

    /// <inheritdoc/>
    public IDisposable Subscribe(IObserver<T> observer)
    {
        Volatile.Write(ref _observer, observer);
        return Scope.Create(this, static self => Volatile.Write(ref self._observer, null));
    }

    /// <summary>Sends a value to the observer.</summary>
    /// <param name="value">The value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Emit(T value) => Volatile.Read(ref _observer)?.OnNext(value);

    /// <summary>Sends a failure to the observer.</summary>
    /// <param name="error">The failure.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Fail(Exception error) => Volatile.Read(ref _observer)?.OnError(error);

    /// <summary>Sends completion to the observer.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Complete() => Volatile.Read(ref _observer)?.OnCompleted();
}
