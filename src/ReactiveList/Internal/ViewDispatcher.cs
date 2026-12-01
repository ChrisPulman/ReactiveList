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

    /// <summary>The callback run on the view scheduler.</summary>
    private readonly Action _run;

    /// <summary>The callback run when the coalescing window elapses.</summary>
    private readonly Action _onWindowElapsed;

    /// <summary>Non-zero while a drain is waiting to run.</summary>
    private int _scheduled;

    /// <summary>Non-zero once the dispatcher has been disposed.</summary>
    private int _disposed;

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
        _run = Run;
        _onWindowElapsed = OnWindowElapsed;
    }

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

        if (_throttle <= TimeSpan.Zero)
        {
            _ = ReactiveListScheduler.Schedule(_scheduler, TimeSpan.Zero, _run);
            return;
        }

        _ = ReactiveListScheduler.Schedule(ReactiveListScheduler.Default, _throttle, _onWindowElapsed);
    }

    /// <summary>Stops scheduling and drops any drain that has not run yet.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Dispose() => Volatile.Write(ref _disposed, 1);

    /// <summary>Hands the elapsed coalescing window to the view scheduler.</summary>
    private void OnWindowElapsed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _ = ReactiveListScheduler.Schedule(_scheduler, TimeSpan.Zero, _run);
    }

    /// <summary>Clears the pending flag, then drains.</summary>
    private void Run()
    {
        _ = Interlocked.Exchange(ref _scheduled, 0);
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _drain();
    }
}
