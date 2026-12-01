// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>
/// Lets an owner stop work that runs on another thread without waiting for it. Work runs between <see cref="TryEnter"/> and
/// <see cref="Exit"/>. Once <see cref="Close"/> has returned, <see cref="TryEnter"/> always fails, so no new unit of work starts.
/// </summary>
/// <remarks>
/// <see cref="Close"/> never waits, so it is safe to call from inside a unit of work, from a handler it raised, or from the
/// scheduler thread. A unit of work that started before <see cref="Close"/> may still be running when it returns.
/// An owner that must not touch shared state until that work has finished keeps its units short and free of user callbacks,
/// closes the gate, and then waits until <see cref="IsIdle"/> is <see langword="true"/> from a thread that is not inside a unit of work.
/// </remarks>
internal sealed class DisposalGate
{
    /// <summary>The bit that marks the gate closed. The remaining bits count the units of work in progress.</summary>
    private const int ClosedBit = int.MinValue;

    /// <summary>The closed bit and the number of units of work in progress.</summary>
    private int _state;

    /// <summary>Gets a value indicating whether the gate was closed.</summary>
    internal bool IsClosed => Volatile.Read(ref _state) < 0;

    /// <summary>Gets a value indicating whether no unit of work is in progress.</summary>
    internal bool IsIdle => (Volatile.Read(ref _state) & int.MaxValue) == 0;

    /// <summary>Starts a unit of work unless the gate is closed.</summary>
    /// <returns><see langword="true"/> when the work may run, and <see cref="Exit"/> must then be called.</returns>
    internal bool TryEnter()
    {
        while (true)
        {
            var state = Volatile.Read(ref _state);
            if (state < 0)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _state, state + 1, state) == state)
            {
                return true;
            }
        }
    }

    /// <summary>Ends a unit of work started by <see cref="TryEnter"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Exit() => Interlocked.Decrement(ref _state);

    /// <summary>Closes the gate so that no further unit of work starts. Does not wait for work in progress.</summary>
    internal void Close()
    {
        while (true)
        {
            var state = Volatile.Read(ref _state);
            if (state < 0 || Interlocked.CompareExchange(ref _state, state | ClosedBit, state) == state)
            {
                return;
            }
        }
    }
}
