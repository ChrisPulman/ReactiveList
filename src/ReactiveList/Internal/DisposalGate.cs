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
/// When <see cref="Close"/> returns, no unit of work is running on another thread and none can start, so nothing runs after disposal.
/// It skips the wait when the calling thread is inside a unit, so disposing from a handler raised by a unit, or from the
/// scheduler thread, returns at once. Units must stay short, because <see cref="Close"/> waits for them.
/// </remarks>
internal sealed class DisposalGate
{
    /// <summary>The bit that marks the gate closed. The remaining bits count the units of work in progress.</summary>
    private const int ClosedBit = int.MinValue;

    /// <summary>The closed bit and the number of units of work in progress.</summary>
    private int _state;

    /// <summary>The managed thread id that most recently started a unit of work.</summary>
    private int _enteredThread;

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

            Volatile.Write(ref _enteredThread, Environment.CurrentManagedThreadId);
            if (Interlocked.CompareExchange(ref _state, state + 1, state) == state)
            {
                return true;
            }
        }
    }

    /// <summary>Ends a unit of work started by <see cref="TryEnter"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Exit() => Interlocked.Decrement(ref _state);

    /// <summary>
    /// Closes the gate so that no further unit of work starts, then waits for units that other threads already started.
    /// It does not wait when the calling thread is itself inside a unit, so disposing from a handler is safe.
    /// </summary>
    internal void Close()
    {
        while (true)
        {
            var state = Volatile.Read(ref _state);
            if (state < 0 || Interlocked.CompareExchange(ref _state, state | ClosedBit, state) == state)
            {
                break;
            }
        }

        if (Volatile.Read(ref _enteredThread) != Environment.CurrentManagedThreadId)
        {
            WaitUntilIdle();
        }
    }

    /// <summary>Waits for units started on other threads. A unit is only a few collection operations and the events they raise, so this ends as soon as those return.</summary>
    private void WaitUntilIdle()
    {
        SpinWait spinner = default;
        while (!IsIdle)
        {
            spinner.SpinOnce(-1);
        }
    }
}
