// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Receives the values that configure a dynamic view. The first value is only recorded, so the view can start with it, and every
/// later value goes to the view. One observer serves both the probe and the live subscription, so neither needs a closure or a wrapper.
/// </summary>
/// <typeparam name="TValue">The value type.</typeparam>
internal sealed class FirstValueRelay<TValue> : IObserver<TValue>
{
    /// <summary>Applies later values, or <see langword="null"/> while the first value is being probed.</summary>
    private Action<TValue>? _apply;

    /// <summary>Whether the next live value is the replay of the first value.</summary>
    private bool _skipFirst;

    /// <summary>Gets a value indicating whether a first value was recorded.</summary>
    internal bool HasInitial { get; private set; }

    /// <summary>Gets the first value that was recorded.</summary>
    internal TValue? Initial { get; private set; }

    /// <inheritdoc/>
    public void OnNext(TValue value)
    {
        if (Volatile.Read(ref _apply) is { } apply)
        {
            if (_skipFirst)
            {
                _skipFirst = false;
                return;
            }

            apply(value);
            return;
        }

        if (HasInitial)
        {
            return;
        }

        Initial = value;
        HasInitial = true;
    }

    /// <inheritdoc/>
    public void OnError(Exception error)
    {
        // A failure while probing only ends the probe. A failure of the live subscription surfaces to its publisher.
        if (Volatile.Read(ref _apply) is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted()
    {
    }

    /// <summary>Sends every later value to the view.</summary>
    /// <param name="apply">Applies a value.</param>
    internal void Attach(Action<TValue> apply)
    {
        // The live subscription replays the first value again, which the view already started with.
        _skipFirst = HasInitial;
        Volatile.Write(ref _apply, apply);
    }
}
