// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if REACTIVELIST_REACTIVE
namespace ReactiveList.Reactive.Internal;
#else
namespace ReactiveList.Internal;
#endif

/// <summary>Coalesces source notifications into at most one pending drain on the view scheduler.</summary>
internal sealed class ViewDispatcher
{
    /// <summary>The scheduler that runs the drain callback.</summary>
    private readonly ISequencer _scheduler;

    /// <summary>The coalescing window, or zero to drain as soon as possible.</summary>
    private readonly TimeSpan _throttle;

    /// <summary>The callback that applies pending work.</summary>
    private readonly Action _drain;

    /// <summary>Whether the scheduler runs work inline on the calling thread.</summary>
    private readonly bool _immediate;

    /// <summary>The callback run on the view scheduler, created when a request first has to be scheduled.</summary>
    private Action? _run;

    /// <summary>The callback run when the coalescing window elapses, created when a request first has to be scheduled.</summary>
    private Action? _onWindowElapsed;

    /// <summary>Non-zero while a drain is waiting to run.</summary>
    private int _scheduled;

    /// <summary>Non-zero once the dispatcher has been disposed.</summary>
    private int _disposed;

    /// <summary>The handle of the drain or coalescing timer that is waiting to run, or <see langword="null"/>.</summary>
    private ScheduledHandle? _pending;

    /// <summary>The number of drains requested so far.</summary>
    private long _tickets;

    /// <summary>Initializes a new instance of the <see cref="ViewDispatcher"/> class.</summary>
    /// <param name="scheduler">The scheduler that runs the drain.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <param name="drain">The callback that applies pending work.</param>
    internal ViewDispatcher(ISequencer scheduler, TimeSpan throttle, Action drain)
    {
        ArgumentExceptionHelper.ThrowIfNull(scheduler);
        ArgumentExceptionHelper.ThrowIfNull(drain);

        _scheduler = scheduler;
        _throttle = throttle;
        _drain = drain;
        _immediate = ReferenceEquals(scheduler, ReactiveListScheduler.Immediate);
    }

    /// <summary>Gets a value indicating whether a request drains on the calling thread at once, with no timer and no scheduling, so no dispatcher is needed.</summary>
    /// <param name="scheduler">The scheduler that would run the drain.</param>
    /// <param name="throttle">The coalescing window.</param>
    /// <returns><see langword="true"/> when requests drain on the calling thread.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsImmediate(ISequencer scheduler, TimeSpan throttle) =>
        throttle <= TimeSpan.Zero && ReferenceEquals(scheduler, ReactiveListScheduler.Immediate);

    /// <summary>Requests a drain after new work was captured.</summary>
    internal void Notify()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (_throttle <= TimeSpan.Zero && _immediate)
        {
            _drain();
            return;
        }

        if (Interlocked.Exchange(ref _scheduled, 1) != 0)
        {
            return;
        }

        // Numbered before scheduling so a handle that reaches Track late can tell it is older than one already recorded.
        var ticket = Interlocked.Increment(ref _tickets);
        Track(
            ticket,
            _throttle <= TimeSpan.Zero
                ? ReactiveListScheduler.Schedule(_scheduler, TimeSpan.Zero, _run ??= Run)
                : ReactiveListScheduler.Schedule(ReactiveListScheduler.Default, _throttle, _onWindowElapsed ??= OnWindowElapsed));
    }

    /// <summary>Stops scheduling and cancels any drain or coalescing timer that has not run yet, so a scheduler does not keep the view alive.</summary>
    internal void Dispose()
    {
        Volatile.Write(ref _disposed, 1);
        Interlocked.Exchange(ref _pending, null)?.Handle.Dispose();
    }

    /// <summary>Hands the elapsed coalescing window to the view scheduler.</summary>
    internal void OnWindowElapsed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        Track(Interlocked.Increment(ref _tickets), ReactiveListScheduler.Schedule(_scheduler, TimeSpan.Zero, _run ??= Run));
    }

    /// <summary>Clears the pending flag, then drains.</summary>
    internal void Run()
    {
        _ = Interlocked.Exchange(ref _scheduled, 0);
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _drain();
    }

    /// <summary>Remembers the scheduled work so disposal can cancel it.</summary>
    /// <param name="ticket">The request number of the scheduled work.</param>
    /// <param name="handle">The handle of the scheduled work.</param>
    private void Track(long ticket, IDisposable handle)
    {
        Install(new(ticket, handle));
        if (Volatile.Read(ref _disposed) == 0)
        {
            return;
        }

        Interlocked.Exchange(ref _pending, null)?.Handle.Dispose();
    }

    /// <summary>Records a handle unless a newer request is already recorded.</summary>
    /// <param name="entry">The numbered handle.</param>
    private void Install(ScheduledHandle entry)
    {
        while (true)
        {
            var current = Volatile.Read(ref _pending);

            // A newer request can only exist once this one has run, so this handle is finished and must not cancel the newer one.
            if (current is not null && current.Ticket > entry.Ticket)
            {
                return;
            }

            if (!ReferenceEquals(Interlocked.CompareExchange(ref _pending, entry, current), current))
            {
                continue;
            }

            current?.Handle.Dispose();
            return;
        }
    }
}
