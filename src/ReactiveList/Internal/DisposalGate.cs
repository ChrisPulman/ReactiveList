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
/// Units never overlap on different threads: a drain owns its collections, so one thread at a time enters the gate. That lets
/// <see cref="Exit"/> be a plain store and <see cref="TryEnter"/> cost a single fence, instead of two atomic updates of a shared count.
/// </remarks>
internal sealed class DisposalGate
{
    /// <summary>The nesting depth of the unit of work in progress, written only by the thread that owns the gate.</summary>
    private int _depth;

    /// <summary>The managed thread id that most recently started a unit of work from depth zero.</summary>
    private int _owner;

    /// <summary>Non-zero once <see cref="Close"/> was called.</summary>
    private int _closed;

    /// <summary>Gets a value indicating whether the gate was closed.</summary>
    internal bool IsClosed => Volatile.Read(ref _closed) != 0;

    /// <summary>Gets a value indicating whether no unit of work is in progress.</summary>
    internal bool IsIdle => Volatile.Read(ref _depth) == 0;

    /// <summary>Starts a unit of work unless the gate is closed.</summary>
    /// <returns><see langword="true"/> when the work may run, and <see cref="Exit"/> must then be called.</returns>
    internal bool TryEnter()
    {
        var depth = Volatile.Read(ref _depth);
        if (depth == 0)
        {
            Volatile.Write(ref _owner, Environment.CurrentManagedThreadId);
        }
        else
        {
            Debug.Assert(Volatile.Read(ref _owner) == Environment.CurrentManagedThreadId, "A second thread entered the gate while a unit of work was running.");
        }

        Volatile.Write(ref _depth, depth + 1);

        // The fence pairs with the one in Close: either this sees the closed flag or Close sees this unit.
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref _closed) == 0)
        {
            return true;
        }

        Volatile.Write(ref _depth, depth);
        return false;
    }

    /// <summary>Ends a unit of work started by <see cref="TryEnter"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Exit() => Volatile.Write(ref _depth, Volatile.Read(ref _depth) - 1);

    /// <summary>
    /// Closes the gate so that no further unit of work starts, then waits for a unit that another thread already started.
    /// It does not wait when the calling thread is itself inside a unit, so disposing from a handler is safe.
    /// </summary>
    internal void Close()
    {
        // The exchange is a full fence, so the depth read below cannot be older than the flag.
        _ = Interlocked.Exchange(ref _closed, 1);
        if (Volatile.Read(ref _depth) == 0 || Volatile.Read(ref _owner) == Environment.CurrentManagedThreadId)
        {
            return;
        }

        WaitUntilIdle();
    }

    /// <summary>Waits for a unit started on another thread. A unit is only a few collection operations and the events they raise, so this ends as soon as those return.</summary>
    private void WaitUntilIdle()
    {
        SpinWait spinner = default;
        while (!IsIdle)
        {
            spinner.SpinOnce();
        }
    }
}
