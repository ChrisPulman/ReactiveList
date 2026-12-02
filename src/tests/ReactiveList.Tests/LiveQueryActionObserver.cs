// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>An observer that runs the actions a test hands it, so a test can act while a notification is being delivered.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="onNext">Runs for each value.</param>
/// <param name="onCompleted">Runs on completion.</param>
internal sealed class LiveQueryActionObserver<T>(Action<T> onNext, Action onCompleted) : IObserver<T>
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(T value) => onNext(value);

    /// <inheritdoc/>
    public void OnError(Exception error)
    {
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => onCompleted();
}
