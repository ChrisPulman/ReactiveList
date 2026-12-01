// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveList.Tests;

/// <summary>Holds scheduled work until a test runs it, and lets a test interleave other calls while a schedule request is in progress.</summary>
internal sealed class ControllableSequencer : ISequencer
{
    /// <summary>Guards <see cref="_queued"/>.</summary>
    private readonly Lock _gate = new();

    /// <summary>The work waiting to run.</summary>
    private readonly Queue<Action> _queued = [];

    /// <summary>The number of schedule requests received.</summary>
    private int _requests;

    /// <inheritdoc/>
    public DateTimeOffset Now => Sequencer.Immediate.Now;

#if !REACTIVELIST_REACTIVE
    /// <inheritdoc/>
    public long Timestamp => Sequencer.Immediate.Timestamp;
#endif

    /// <summary>Gets or sets the callback that decides whether the request with the given one-based ordinal runs inline before the schedule call returns.</summary>
    internal Func<int, bool>? RunInline { get; set; }

    /// <summary>Gets or sets the callback invoked with the ordinal of each request after it was accepted and before the schedule call returns.</summary>
    internal Action<int>? Accepted { get; set; }

    /// <summary>Gets the number of schedule requests received.</summary>
    internal int Requests => Volatile.Read(ref _requests);

    /// <summary>Gets the number of work items waiting to run.</summary>
    internal int QueuedCount
    {
        get
        {
            lock (_gate)
            {
                return _queued.Count;
            }
        }
    }

#if REACTIVELIST_REACTIVE
    /// <inheritdoc/>
    public IDisposable Schedule<TState>(TState state, Func<ISequencer, TState, IDisposable> action)
    {
        var ticket = new System.Reactive.Disposables.BooleanDisposable();
        Accept(() =>
        {
            if (!ticket.IsDisposed)
            {
                _ = action(this, state);
            }
        });
        return ticket;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IDisposable Schedule<TState>(TState state, TimeSpan dueTime, Func<ISequencer, TState, IDisposable> action) => Schedule(state, action);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IDisposable Schedule<TState>(TState state, DateTimeOffset dueTime, Func<ISequencer, TState, IDisposable> action) => Schedule(state, action);
#else
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Schedule(IWorkItem item) => Accept(item.Execute);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Schedule(IWorkItem item, long dueTimestamp) => Accept(item.Execute);
#endif

    /// <summary>Runs every queued work item, including work queued while running.</summary>
    internal void RunAll()
    {
        while (true)
        {
            Action next;
            lock (_gate)
            {
                if (_queued.Count == 0)
                {
                    return;
                }

                next = _queued.Dequeue();
            }

            next();
        }
    }

    /// <summary>Accepts one schedule request.</summary>
    /// <param name="run">Runs the requested work.</param>
    private void Accept(Action run)
    {
        var ordinal = Interlocked.Increment(ref _requests);
        if (RunInline?.Invoke(ordinal) == true)
        {
            run();
        }
        else
        {
            lock (_gate)
            {
                _queued.Enqueue(run);
            }
        }

        Accepted?.Invoke(ordinal);
    }
}
